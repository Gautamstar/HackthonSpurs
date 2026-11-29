using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace HackthonSpurs.Documents.Persistence.Migrations;

/// <summary>Prepare append-only proof actions and renewal integrity without enabling or performing the switch.</summary>
[DbContext(typeof(DocumentsDb))]
[Migration("20261129113000_ScopedProofActionsExpand")]
public sealed class ScopedProofActionsExpand : Migration
{
    /// <summary>Install empty action and switch ledgers and standby renewal fences through migrationBuilder.</summary>
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        SET LOCAL lock_timeout = '5s';
        SET LOCAL statement_timeout = '30s';

        CREATE TABLE private_proof_switch (
            version integer PRIMARY KEY CHECK (version = 1),
            applied_at timestamptz NOT NULL
        );
        CREATE TABLE private_proof_case_actions (
            operation_id uuid PRIMARY KEY,
            event_id uuid NOT NULL,
            line_id uuid NOT NULL REFERENCES private_product_lines (id) ON DELETE RESTRICT,
            actor_id uuid NOT NULL REFERENCES workspace_users ("Id") ON DELETE RESTRICT,
            action text NOT NULL CHECK (action IN ('establish','link','renew','rely')),
            reason text NOT NULL CHECK (octet_length(reason) BETWEEN 1 AND 4096),
            request_hash text NOT NULL CHECK (request_hash ~ '^[a-f0-9]{64}$'),
            recorded_at timestamptz NOT NULL DEFAULT clock_timestamp()
        );
        CREATE INDEX ix_proof_case_actions_line ON private_proof_case_actions (line_id, recorded_at DESC, operation_id);

        ALTER TABLE private_product_links
            ADD COLUMN renewed_from uuid,
            ADD CONSTRAINT uq_proof_link_exact_parent UNIQUE (id, line_id, source_document_id, source_hash, row_key),
            ADD CONSTRAINT ck_proof_link_no_self_parent CHECK (renewed_from <> id),
            ADD CONSTRAINT fk_proof_link_exact_parent FOREIGN KEY
                (renewed_from, line_id, source_document_id, source_hash, row_key)
                REFERENCES private_product_links (id, line_id, source_document_id, source_hash, row_key) ON DELETE RESTRICT;
        CREATE UNIQUE INDEX ux_proof_link_one_successor ON private_product_links (renewed_from) WHERE renewed_from IS NOT NULL;
        CREATE UNIQUE INDEX ux_proof_link_root_hash ON private_product_links (line_id, source_hash) WHERE renewed_from IS NULL;
        CREATE UNIQUE INDEX ux_proof_link_root_row ON private_product_links
            (line_id, source_document_id, row_key) WHERE renewed_from IS NULL;
        """);

    /// <summary>Keep action history and rollback using reviewed application binaries, never by dropping migrationBuilder objects.</summary>
    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new NotSupportedException("This expansion is forward-only; use the verified product proof compatibility binary.");

    /// <summary>Preserve the frozen modelBuilder target because these ledgers use explicit SQL.</summary>
    protected override void BuildTargetModel(ModelBuilder modelBuilder) => CandidateReviewTargetModel.Build(modelBuilder);
}
