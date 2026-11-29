"""Exact, pre-activation-only schema and evidence checks for the disposable S2 rehearsal."""

from hashlib import sha256
import json
import time
from types import SimpleNamespace
import unittest

# Pinned from the reviewed migrations in S1 993f9ef and the 2d686bd candidate, not the test DB.
S1_HISTORY = (
    "20261127234505_InitialDocuments",
    "20261128001500_AddDocumentChunks",
    "20261128002954_WorkerLeases",
    "20261128012825_DocumentOcrRouting",
    "20261128015155_DurableDocumentIndex",
    "20261128042412_WorkspaceAccess",
    "20261128190000_PrivateOriginalMirror",
    "20261128191000_CandidateReviewHistory",
    "20261128192000_PrivateProductProof",
    "20261129080000_DocumentObservationProjection",
)
APPENDED_HISTORY = (
    "20261129100100_ApplicabilityIndexes",
    "20261129110000_ScopedProductReadFloor",
    "20261129111000_WorkContinuation",
    "20261129113000_ScopedProofActionsExpand",
)
HISTORY_QUERY = 'SELECT "MigrationId" FROM "__EFMigrationsHistory" ORDER BY "MigrationId";'
NEW_NULLABLE = {"private_product_lines": {"scope_id", "scope_row_key"}, "private_product_links": {"renewed_from"}}
EXPANSION_TABLES = (
    "private_product_scopes", "private_proof_case_actions", "private_proof_switch",
    "workspace_work_continuations", "workspace_work_continuation_ops",
)
EXPANSION_INDEXES = (
    "ix_applicability_part", "ix_applicability_reverse_link", "ix_product_line_bom_key",
    "ix_proof_case_actions_line", "ux_product_line_legacy_key", "ux_product_line_scoped_key",
    "ux_product_line_scoped_row", "ux_proof_link_one_successor", "ux_proof_link_root_hash", "ux_proof_link_root_row",
)
INDEX_STATUS = f"""
    SELECT c.relname || ':' || i.indisvalid || ':' || i.indisready FROM pg_index i
    JOIN pg_class c ON c.oid = i.indexrelid JOIN pg_namespace n ON n.oid = c.relnamespace
    WHERE n.nspname='public' AND c.relname IN ({", ".join(repr(name) for name in EXPANSION_INDEXES)}) ORDER BY c.relname;
"""


def wait(probe, predicate, description, timeout=60):
    """Check a local synthetic condition from probe until predicate is true or the given timeout elapses."""
    deadline = time.monotonic() + timeout
    while time.monotonic() < deadline:
        observed = probe()
        if predicate(observed):
            return observed
        time.sleep(.18)
    raise AssertionError(description)


def assert_history(rows, expanded):
    """Require ordered migration IDs in rows to equal pinned S1 or the exact reviewed expansion."""
    expected = S1_HISTORY + (APPENDED_HISTORY if expanded else ())
    actual = tuple(rows)
    if actual != expected:
        raise AssertionError(f"Unexpected EF history: expected {expected!r}, got {actual!r}")


def assert_schema(test, stack, expanded):
    """Verify exact history, physical DDL, and absence of switch or scoped data on the legacy fixture."""
    assert_history(stack.sql(HISTORY_QUERY).splitlines(), expanded)
    test.assertEqual(stack.sql(INDEX_STATUS).splitlines(),
                     [name + ":true:true" for name in sorted(EXPANSION_INDEXES)] if expanded else [])
    names = [f"{table}.{name}:YES" for table, added in NEW_NULLABLE.items() for name in added]
    columns = stack.sql("""
        SELECT table_name || '.' || column_name || ':' || is_nullable FROM information_schema.columns
        WHERE table_schema='public' AND (
            (table_name='private_product_lines' AND column_name IN ('scope_id', 'scope_row_key')) OR
            (table_name='private_product_links' AND column_name='renewed_from')) ORDER BY 1;
    """).splitlines()
    test.assertEqual(columns, sorted(names) if expanded else [])
    if not expanded:
        relations = ", ".join(f"('public.{table}')" for table in EXPANSION_TABLES)
        test.assertEqual(stack.sql(f"SELECT count(*) FROM (VALUES {relations}) r(name) "
                                   "WHERE to_regclass(r.name) IS NOT NULL;"), "0")
        return
    for table in EXPANSION_TABLES:
        test.assertEqual(stack.sql(f"SELECT count(*) FROM {table};"), "0", f"Expected empty {table} before S1 re-entry")
    test.assertEqual(stack.sql("""
        SELECT EXISTS (SELECT 1 FROM pg_constraint WHERE conrelid='private_product_lines'::regclass
          AND contype='u' AND pg_get_constraintdef(oid)='UNIQUE (product_key, line_key)')::text;
    """), "true", "Do not re-enter S1 after the legacy uniqueness fence has been removed")


def assert_s2_index_shapes(test, stack):
    """Require both S2 indexes' exact B-tree table, ordered keys/options/collations and predicate."""
    rows = stack.sql("""
        SELECT json_build_array(idx.relname, target.relname, am.amname, ix.indisunique, ix.indnkeyatts,
          ARRAY(SELECT a.attname || ':' || k.opts || ':' || coalesce(c.collname,'-')
            FROM unnest(ix.indkey::smallint[], ix.indoption::smallint[], ix.indcollation::oid[])
              WITH ORDINALITY AS k(attribute, opts, collation_id, ordinal)
            JOIN pg_attribute a ON a.attrelid=ix.indrelid AND a.attnum=k.attribute
            LEFT JOIN pg_collation c ON c.oid=k.collation_id ORDER BY k.ordinal),
          pg_get_expr(ix.indpred, ix.indrelid), ix.indisvalid, ix.indisready)::text
        FROM pg_index ix JOIN pg_class idx ON idx.oid=ix.indexrelid
        JOIN pg_class target ON target.oid=ix.indrelid JOIN pg_am am ON am.oid=idx.relam
        WHERE idx.oid IN ('public.ix_applicability_part'::regclass, 'public.ix_applicability_reverse_link'::regclass)
        ORDER BY idx.relname;
    """)
    part_predicate = ("((field_name = 'partId'::text) AND (source_status = 'candidate'::text) AND "
                      "(normalized IS NOT NULL) AND (octet_length(normalized) <= 1024))")
    test.assertEqual([json.loads(row) for row in rows.splitlines()], [
        ["ix_applicability_part", "document_observation_fields", "btree", False, 4,
         ["projection_version:0:-", "normalized:0:C", "document_id:0:-", "row_key:0:C"], part_predicate, True, True],
        ["ix_applicability_reverse_link", "private_product_links", "btree", False, 2,
         ["source_document_id:0:-", "id:0:-"], None, True, True],
    ])


def assert_index_path(test, stack, statement, table, indexes, terms, ordered=False):
    """Parse the plan for statement; require a named index on table and actual condition terms."""
    sort = "SET LOCAL enable_sort=off;" if ordered else ""
    raw = stack.sql(f"BEGIN; SET LOCAL enable_seqscan=off; {sort} "
                    f"EXPLAIN (FORMAT JSON, COSTS OFF) {statement}; ROLLBACK;")
    plan = json.loads(raw)[0]["Plan"]
    test.assertIn(plan["Node Type"], ("Index Scan", "Index Only Scan"))
    test.assertEqual(plan["Relation Name"], table)
    test.assertIn(plan["Index Name"], indexes)
    for term in terms:
        test.assertIn(term, plan["Index Cond"])
    return plan["Index Name"]


def legacy_fingerprint(rows, new_nullable, expanded):
    """Hash every S1 field in rows, excluding only named expansion keys proven null after expand."""
    canonical = []
    for row in rows:
        expected = new_nullable if expanded else set()
        if row.keys() & new_nullable != expected or any(row[name] != "null" for name in expected):
            raise AssertionError("Expected expansion columns to be absent in S1 or present and NULL before activation")
        canonical.append(json.dumps({key: value for key, value in row.items() if key not in new_nullable},
                                    sort_keys=True, ensure_ascii=False))
    content = "\n".join(sorted(canonical)).encode("utf-8")
    return len(canonical), sha256(content).hexdigest()


def legacy_snapshot(stack, tables, expanded):
    """Hash the fixture tables as canonical PG JSON field tokens, without dropping old null or numeric fields."""
    result = {}
    for table in tables:
        # Casting each jsonb value to text preserves nested JSON and exact numeric tokens in Python.
        output = stack.sql(f"""
          SELECT (SELECT jsonb_object_agg(col.key, col.value::text)
                  FROM jsonb_each(to_jsonb(r)) AS col)::text FROM {table} AS r;
        """)
        result[table] = legacy_fingerprint((json.loads(line) for line in output.splitlines()),
                                           NEW_NULLABLE.get(table, set()), expanded)
    return result


class OfflineMigrationOracle(unittest.TestCase):
    """Reject weakened history or data comparison rules without Docker or a database."""

    def test_rejects_missing_reordered_unknown_or_mutated_history(self):
        """Require the exact immutable S1 prefix and four reviewed successors, with no extras."""
        current = S1_HISTORY + APPENDED_HISTORY
        assert_history(S1_HISTORY, expanded=False)
        assert_history(current, expanded=True)
        for wrong in (current[:-1], current + ("unknown",), ("mutated",) + current[1:],
                      S1_HISTORY + tuple(reversed(APPENDED_HISTORY))):
            with self.assertRaises(AssertionError):
                assert_history(wrong, expanded=True)
        with self.assertRaises(AssertionError):
            assert_history(current, expanded=False)

    def test_only_new_null_columns_are_ignored(self):
        """Fail on any changed/removed old key or one actual new value; narrow expected additions pass."""
        added = NEW_NULLABLE["private_product_lines"]
        row = {"id": '"legacy"', "payload": '{"cost":689.8}', "old_nullable": "null"}
        post = row | dict.fromkeys(added, "null")
        before = legacy_fingerprint([row], added, expanded=False)
        self.assertEqual(legacy_fingerprint([post], added, expanded=True), before)
        for bad in (post | {"payload": '{"cost":690.0}'}, post | {"old_nullable": '"changed"'},
                    {k: v for k, v in post.items() if k != "old_nullable"}):
            self.assertNotEqual(legacy_fingerprint([bad], added, expanded=True), before)
        with self.assertRaises(AssertionError):
            legacy_fingerprint([post | {"scope_id": '"new scope"'}], added, expanded=True)
        with self.assertRaises(AssertionError):
            legacy_fingerprint([row], added, expanded=True)

    def test_plan_requires_expected_condition_and_index(self):
        """Do not trust an index name alone, or an Index Cond for the wrong synthetic source."""
        plan = {"Node Type": "Index Scan", "Relation Name": "private_product_links",
                "Index Name": "uq_proof_link_exact_parent", "Index Cond": "(source_document_id = 'wrong')"}
        stack = SimpleNamespace(sql=lambda _: json.dumps([{"Plan": plan}]))
        with self.assertRaises(AssertionError):
            assert_index_path(self, stack, "", "private_product_links", (plan["Index Name"],), ("'expected'",))
        with self.assertRaises(AssertionError):
            assert_index_path(self, stack, "", "private_product_links", ("ix_applicability_reverse_link",), ("'wrong'",))


if __name__ == "__main__":
    unittest.main()
