using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace HackthonSpurs.Documents.Persistence.Migrations;

/// <summary>Add private account-level navigation state without changing document, review or proof history.</summary>
[DbContext(typeof(DocumentsDb))]
[Migration("20261129111000_WorkContinuation")]
public sealed class WorkContinuation : Migration
{
    /// <summary>Expand using migrationBuilder; existing binaries do not use either new table.</summary>
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        SET LOCAL lock_timeout = '5s';

        CREATE TABLE workspace_work_continuations (
            account_id uuid PRIMARY KEY REFERENCES workspace_users ("Id"),
            version integer NOT NULL CHECK (version > 0),
            target jsonb,
            source_fingerprint text CHECK (source_fingerprint ~ '^[a-f0-9]{64}$'),
            saved_at timestamptz NOT NULL,
            CHECK ((target IS NULL) = (source_fingerprint IS NULL)),
            CHECK (target IS NULL OR (jsonb_typeof(target) = 'object' AND octet_length(target::text) <= 2048))
        );

        CREATE TABLE workspace_work_continuation_ops (
            account_id uuid NOT NULL REFERENCES workspace_work_continuations (account_id),
            operation_id uuid NOT NULL,
            request_fingerprint text NOT NULL CHECK (request_fingerprint ~ '^[a-f0-9]{64}$'),
            applied_version integer NOT NULL CHECK (applied_version > 0),
            PRIMARY KEY (account_id, operation_id),
            UNIQUE (account_id, applied_version)
        );
        """);

    /// <summary>Keep private work state when rolling back binaries; migrationBuilder does not delete the tables.</summary>
    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new NotSupportedException("Work continuation storage is forward-only; roll back application binaries.");

    /// <summary>Keep the frozen EF modelBuilder unchanged; private continuation tables are SQL-owned.</summary>
    protected override void BuildTargetModel(ModelBuilder modelBuilder) => CandidateReviewTargetModel.Build(modelBuilder);
}
