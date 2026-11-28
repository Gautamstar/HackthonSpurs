using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HackthonSpurs.Documents.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class CandidateReviewHistory : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "candidate_review_sources",
                columns: table => new
                {
                    DocumentId = table.Column<Guid>(type: "uuid", nullable: false),
                    AssertionId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    ProjectionVersion = table.Column<int>(type: "integer", nullable: false),
                    SourceJson = table.Column<string>(type: "jsonb", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_candidate_review_sources", x => new { x.DocumentId, x.AssertionId });
                    table.ForeignKey(
                        name: "FK_candidate_review_sources_document_jobs_DocumentId",
                        column: x => x.DocumentId,
                        principalTable: "document_jobs",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "candidate_review_decisions",
                columns: table => new
                {
                    DocumentId = table.Column<Guid>(type: "uuid", nullable: false),
                    AssertionId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Version = table.Column<int>(type: "integer", nullable: false),
                    OperationId = table.Column<Guid>(type: "uuid", nullable: false),
                    Fingerprint = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Action = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    CorrectedValue = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    CorrectedUnit = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    Reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: false),
                    DecidedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_candidate_review_decisions", x => new { x.DocumentId, x.AssertionId, x.Version });
                    table.CheckConstraint("ck_candidate_review_action", "\"Action\" IN ('accept', 'correct', 'reject', 'unresolved')");
                    table.CheckConstraint("ck_candidate_review_correction", "(\"Action\" = 'correct') = (\"CorrectedValue\" IS NOT NULL) AND (\"Action\" = 'correct' OR \"CorrectedUnit\" IS NULL) AND (\"Action\" <> 'correct' OR \"Reason\" IS NOT NULL)");
                    table.CheckConstraint("ck_candidate_review_version", "\"Version\" > 0");
                    table.ForeignKey(
                        name: "FK_candidate_review_decisions_candidate_review_sources_Documen~",
                        columns: x => new { x.DocumentId, x.AssertionId },
                        principalTable: "candidate_review_sources",
                        principalColumns: new[] { "DocumentId", "AssertionId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_candidate_review_decisions_workspace_users_ActorId",
                        column: x => x.ActorId,
                        principalTable: "workspace_users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_candidate_review_decisions_ActorId",
                table: "candidate_review_decisions",
                column: "ActorId");

            migrationBuilder.CreateIndex(
                name: "IX_candidate_review_decisions_DocumentId_AssertionId_Operation~",
                table: "candidate_review_decisions",
                columns: new[] { "DocumentId", "AssertionId", "OperationId" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "candidate_review_decisions");

            migrationBuilder.DropTable(
                name: "candidate_review_sources");
        }
    }
}
