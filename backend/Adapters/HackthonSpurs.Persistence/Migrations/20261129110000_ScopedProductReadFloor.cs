using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace HackthonSpurs.Documents.Persistence.Migrations;

/// <summary>Expand private proof with immutable scope pins while retaining the existing global unique constraint.</summary>
[DbContext(typeof(DocumentsDb))]
[Migration("20261129110000_ScopedProductReadFloor")]
public sealed class ScopedProductReadFloor : Migration
{
    /// <summary>Add empty scope storage and standby uniqueness fences through migrationBuilder, without deriving or adopting rows.</summary>
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        SET LOCAL lock_timeout = '5s';
        SET LOCAL statement_timeout = '30s';

        CREATE TABLE private_product_scopes (
            id uuid PRIMARY KEY,
            bom_document_id uuid NOT NULL,
            projection_version integer NOT NULL CHECK (projection_version > 0),
            scope_key text COLLATE "C" NOT NULL CHECK (octet_length(scope_key) BETWEEN 1 AND 256),
            product_key text COLLATE "C" NOT NULL CHECK (octet_length(product_key) BETWEEN 1 AND 256),
            revision text COLLATE "C" NOT NULL CHECK (octet_length(revision) BETWEEN 1 AND 256),
            source_fingerprint text NOT NULL CHECK (source_fingerprint ~ '^[a-f0-9]{64}$'),
            citation jsonb NOT NULL CHECK (jsonb_typeof(citation) = 'object'),
            FOREIGN KEY (bom_document_id, projection_version) REFERENCES document_observation_runs
                (document_id, projection_version) ON DELETE RESTRICT,
            CONSTRAINT uq_product_scope_receipt_key UNIQUE (bom_document_id, scope_key, product_key, revision),
            CONSTRAINT uq_product_scope_line_reference UNIQUE (id, bom_document_id, product_key)
        );

        ALTER TABLE private_product_lines
            ADD COLUMN scope_id uuid,
            ADD COLUMN scope_row_key text COLLATE "C",
            ADD CONSTRAINT ck_product_line_scope_shape CHECK (
                (scope_id IS NULL AND scope_row_key IS NULL) OR
                (scope_id IS NOT NULL AND source_document_id IS NOT NULL AND scope_row_key IS NOT NULL
                    AND octet_length(scope_row_key) BETWEEN 1 AND 256)),
            ADD CONSTRAINT fk_product_line_exact_scope FOREIGN KEY (scope_id, source_document_id, product_key)
                REFERENCES private_product_scopes (id, bom_document_id, product_key) ON DELETE RESTRICT;
        CREATE UNIQUE INDEX ux_product_line_legacy_key ON private_product_lines (product_key, line_key) WHERE scope_id IS NULL;
        CREATE UNIQUE INDEX ux_product_line_scoped_key ON private_product_lines (scope_id, line_key) WHERE scope_id IS NOT NULL;
        CREATE UNIQUE INDEX ux_product_line_scoped_row ON private_product_lines (scope_id, scope_row_key) WHERE scope_id IS NOT NULL;
        CREATE INDEX ix_product_line_bom_key ON private_product_lines (source_document_id, product_key, line_key);
        """);

    /// <summary>Leave scopes and their future history in place when rolling back application binaries.</summary>
    /// <param name="migrationBuilder">Migration operation builder, intentionally unused for a destructive rollback.</param>
    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new NotSupportedException("This expansion is forward-only; use the verified product proof compatibility binary.");

    /// <summary>Retain the frozen modelBuilder target because scope tables are SQL-owned.</summary>
    protected override void BuildTargetModel(ModelBuilder modelBuilder) => CandidateReviewTargetModel.Build(modelBuilder);
}
