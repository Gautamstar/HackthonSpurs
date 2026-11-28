using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace HackthonSpurs.Documents.Persistence.Migrations;

/// <summary>Add independent private product and evidence ledgers; never backfill or overwrite receipts or reviews.</summary>
[DbContext(typeof(DocumentsDb))]
[Migration("20261128192000_PrivateProductProof")]
public sealed class PrivateProductProof : Migration
{
    /// <summary>Create restrictive reference keys and uniqueness fences using migrationBuilder.</summary>
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        CREATE TABLE private_product_lines (
            id uuid PRIMARY KEY,
            product_key text COLLATE "C" NOT NULL,
            line_key text COLLATE "C" NOT NULL,
            source_document_id uuid REFERENCES document_jobs ("Id"),
            actor_id uuid NOT NULL REFERENCES workspace_users ("Id"),
            operation_id uuid NOT NULL UNIQUE,
            payload jsonb NOT NULL,
            request_hash char(64) NOT NULL,
            UNIQUE (product_key, line_key)
        );
        CREATE TABLE private_product_links (
            id uuid PRIMARY KEY,
            line_id uuid NOT NULL REFERENCES private_product_lines (id),
            source_document_id uuid NOT NULL REFERENCES document_jobs ("Id"),
            source_hash char(64) NOT NULL,
            row_key char(64) NOT NULL,
            actor_id uuid NOT NULL REFERENCES workspace_users ("Id"),
            operation_id uuid NOT NULL,
            payload jsonb NOT NULL,
            request_hash char(64) NOT NULL,
            UNIQUE (line_id, operation_id),
            UNIQUE (line_id, source_hash),
            UNIQUE (line_id, source_document_id, row_key)
        );
        CREATE TABLE private_product_reliance (
            line_id uuid NOT NULL REFERENCES private_product_lines (id),
            field text COLLATE "C" NOT NULL,
            version integer NOT NULL CHECK (version > 0),
            actor_id uuid NOT NULL REFERENCES workspace_users ("Id"),
            operation_id uuid NOT NULL,
            payload jsonb NOT NULL,
            request_hash char(64) NOT NULL,
            PRIMARY KEY (line_id, field, version),
            UNIQUE (line_id, operation_id)
        );
        """);

    /// <summary>Remove only the new private ledgers when explicitly rolling back using migrationBuilder.</summary>
    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        DROP TABLE private_product_reliance;
        DROP TABLE private_product_links;
        DROP TABLE private_product_lines;
        """);

    /// <summary>Keep the preceding frozen EF model because product ledgers use explicit SQL in modelBuilder.</summary>
    protected override void BuildTargetModel(ModelBuilder modelBuilder) => CandidateReviewTargetModel.Build(modelBuilder);
}
