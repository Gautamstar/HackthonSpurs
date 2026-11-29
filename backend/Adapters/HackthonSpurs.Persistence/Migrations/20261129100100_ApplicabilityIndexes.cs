using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace HackthonSpurs.Documents.Persistence.Migrations;

/// <summary>Index exact normalized part anchors and reverse reads of already recorded private relationships.</summary>
[DbContext(typeof(DocumentsDb))]
[Migration("20261129100100_ApplicabilityIndexes")]
public sealed class ApplicabilityIndexes : Migration
{
    /// <summary>Add bounded exact-key access paths with a short lock timeout via migrationBuilder.</summary>
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        SET LOCAL lock_timeout = '5s';
        SET LOCAL statement_timeout = '30s';
        CREATE INDEX ix_applicability_part ON document_observation_fields
            (projection_version, normalized COLLATE "C", document_id, row_key)
          WHERE field_name = 'partId' AND source_status = 'candidate' AND normalized IS NOT NULL
            AND octet_length(normalized) <= 1024;
        CREATE INDEX ix_applicability_reverse_link ON private_product_links (source_document_id, id);
        """);

    /// <summary>Remove only the derived indexes through migrationBuilder, not any evidence.</summary>
    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        DROP INDEX ix_applicability_reverse_link;
        DROP INDEX ix_applicability_part;
        """);

    /// <summary>Retain the existing modelBuilder target because the private projection tables are SQL-owned.</summary>
    protected override void BuildTargetModel(ModelBuilder modelBuilder) => CandidateReviewTargetModel.Build(modelBuilder);
}
