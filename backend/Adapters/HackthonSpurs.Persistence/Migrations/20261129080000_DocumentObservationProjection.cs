using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace HackthonSpurs.Documents.Persistence.Migrations;

/// <summary>Add an isolated, versioned, provisional projection ledger without rewriting private source material.</summary>
[DbContext(typeof(DocumentsDb))]
[Migration("20261129080000_DocumentObservationProjection")]
public sealed class DocumentObservationProjection : Migration
{
    /// <summary>Expand the schema with empty SQL-owned ledgers using migrationBuilder.</summary>
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        SET LOCAL lock_timeout = '5s';

        CREATE TABLE document_observation_runs (
            document_id uuid NOT NULL REFERENCES document_jobs ("Id"),
            projection_version integer NOT NULL CHECK (projection_version > 0),
            queue_state text NOT NULL DEFAULT 'queued' CHECK (queue_state IN ('queued','processing','terminal')),
            attempt integer NOT NULL DEFAULT 0 CHECK (attempt >= 0),
            source_fingerprint text CHECK (source_fingerprint ~ '^[a-f0-9]{64}$'),
            created_at timestamptz NOT NULL DEFAULT clock_timestamp(),
            ready_at timestamptz NOT NULL DEFAULT clock_timestamp(),
            lease_token uuid,
            lease_until timestamptz,
            terminal_at timestamptz,
            outcome text CHECK (outcome IN ('available','partial','unclassified','unavailable')),
            reader_version text,
            issues jsonb NOT NULL DEFAULT '[]' CHECK (jsonb_typeof(issues) = 'array'),
            observed_rows integer NOT NULL DEFAULT 0 CHECK (observed_rows >= 0),
            row_count integer NOT NULL DEFAULT 0 CHECK (row_count >= 0),
            field_count integer NOT NULL DEFAULT 0 CHECK (field_count >= 0),
            PRIMARY KEY (document_id, projection_version),
            CHECK ((queue_state = 'processing') = (lease_token IS NOT NULL AND lease_until IS NOT NULL)),
            CHECK ((lease_token IS NULL) = (lease_until IS NULL)),
            CHECK ((queue_state = 'terminal') = (outcome IS NOT NULL AND terminal_at IS NOT NULL)),
            CHECK ((outcome IS NULL) = (terminal_at IS NULL))
        );
        CREATE INDEX ix_observation_ready ON document_observation_runs (projection_version, ready_at, document_id)
            WHERE queue_state = 'queued';
        CREATE INDEX ix_observation_leased ON document_observation_runs (projection_version, lease_until, document_id)
            WHERE queue_state = 'processing';

        CREATE TABLE document_observation_rows (
            document_id uuid NOT NULL,
            projection_version integer NOT NULL,
            row_key text COLLATE "C" NOT NULL CHECK (octet_length(row_key) BETWEEN 1 AND 256),
            ordinal integer NOT NULL CHECK (ordinal > 0),
            kind text COLLATE "C" NOT NULL,
            scope_key text COLLATE "C" CHECK (octet_length(scope_key) BETWEEN 1 AND 256),
            label text,
            locator jsonb NOT NULL CHECK (jsonb_typeof(locator) = 'object'),
            issues jsonb NOT NULL CHECK (jsonb_typeof(issues) = 'array'),
            PRIMARY KEY (document_id, projection_version, row_key),
            FOREIGN KEY (document_id, projection_version) REFERENCES document_observation_runs,
            UNIQUE (document_id, projection_version, ordinal)
        );
        CREATE INDEX ix_observation_row_scope ON document_observation_rows
            (projection_version, scope_key, document_id, ordinal);
        CREATE INDEX ix_observation_row_kind ON document_observation_rows
            (projection_version, kind, document_id, ordinal);

        CREATE TABLE document_observation_fields (
            document_id uuid NOT NULL,
            projection_version integer NOT NULL,
            row_key text COLLATE "C" NOT NULL,
            ordinal integer NOT NULL CHECK (ordinal > 0),
            field_name text COLLATE "C" NOT NULL,
            literal text,
            normalized text,
            unit text,
            source_status text COLLATE "C" NOT NULL,
            evidence jsonb NOT NULL CHECK (jsonb_typeof(evidence) = 'array'),
            PRIMARY KEY (document_id, projection_version, row_key, ordinal),
            FOREIGN KEY (document_id, projection_version, row_key) REFERENCES document_observation_rows
        );

        CREATE TABLE document_observation_sweeps (
            projection_version integer PRIMARY KEY CHECK (projection_version > 0),
            after_id uuid,
            upper_id uuid,
            next_sweep_at timestamptz NOT NULL DEFAULT clock_timestamp(),
            CHECK ((after_id IS NULL) = (upper_id IS NULL)),
            CHECK (after_id <= upper_id)
        );
        INSERT INTO document_observation_sweeps (projection_version) VALUES (1);
        """);

    /// <summary>Reject a destructive down migration; revert application binaries without dropping private evidence.</summary>
    /// <param name="migrationBuilder">EF migration builder, left untouched.</param>
    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new NotSupportedException("Observation storage is forward-only; roll back application binaries.");

    /// <summary>Keep the frozen EF snapshot unchanged because the new ledgers use direct SQL.</summary>
    /// <param name="modelBuilder">EF target model builder.</param>
    protected override void BuildTargetModel(ModelBuilder modelBuilder) => CandidateReviewTargetModel.Build(modelBuilder);
}
