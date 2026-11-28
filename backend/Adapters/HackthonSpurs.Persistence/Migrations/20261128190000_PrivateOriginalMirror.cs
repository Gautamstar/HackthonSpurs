using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace HackthonSpurs.Documents.Persistence.Migrations;

/// <summary>Create a SQL-only outbox for optional private original copies; never backfill existing documents.</summary>
[DbContext(typeof(DocumentsDb))]
[Migration("20261128190000_PrivateOriginalMirror")]
public sealed class PrivateOriginalMirror : Migration
{
    /// <summary>Create the independent queue and its partial eligibility index using migrationBuilder.</summary>
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        CREATE TABLE original_mirror_jobs (
            document_id uuid PRIMARY KEY REFERENCES document_jobs ("Id"),
            attempts bigint NOT NULL DEFAULT 0,
            eligible_at timestamptz NOT NULL DEFAULT now(),
            lease_token uuid,
            copied_at timestamptz
        );
        CREATE INDEX ix_original_mirror_due ON original_mirror_jobs (eligible_at, document_id)
            WHERE copied_at IS NULL;
        """);

    /// <summary>Remove only mirror bookkeeping when an operator explicitly rolls this migration back.</summary>
    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("DROP TABLE original_mirror_jobs");

    /// <summary>The outbox uses explicit SQL; preserve the preceding EF model for modelBuilder.</summary>
    protected override void BuildTargetModel(ModelBuilder modelBuilder) => WorkspaceAccessTargetModel.Build(modelBuilder);
}
