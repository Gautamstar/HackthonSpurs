using HackthonSpurs.Resources;
using Microsoft.EntityFrameworkCore;

namespace HackthonSpurs.Documents.Persistence.Mappings;

internal static class CandidateReviewMappings
{
    /// <summary>Map the two additive review tables, their write fences and non-cascading audit references.</summary>
    internal static void Configure(ModelBuilder model)
    {
        var snapshots = model.Entity<CandidateReviewSnapshot>();
        snapshots.ToTable("candidate_review_sources");
        snapshots.HasKey(row => new { row.DocumentId, row.AssertionId });
        snapshots.Property(row => row.AssertionId).HasMaxLength(Policy.ReviewDigestLength);
        snapshots.Property(row => row.SourceJson).HasColumnType("jsonb");
        snapshots.HasOne<DocumentJob>().WithMany().HasForeignKey(row => row.DocumentId).OnDelete(DeleteBehavior.Restrict);

        var events = model.Entity<CandidateReviewEvent>();
        events.ToTable("candidate_review_decisions", table =>
        {
            table.HasCheckConstraint("ck_candidate_review_version", "\"Version\" > 0");
            table.HasCheckConstraint("ck_candidate_review_action", "\"Action\" IN ('accept', 'correct', 'reject', 'unresolved')");
            table.HasCheckConstraint("ck_candidate_review_correction",
                "(\"Action\" = 'correct') = (\"CorrectedValue\" IS NOT NULL) AND " +
                "(\"Action\" = 'correct' OR \"CorrectedUnit\" IS NULL) AND (\"Action\" <> 'correct' OR \"Reason\" IS NOT NULL)");
        });
        events.HasKey(row => new { row.DocumentId, row.AssertionId, row.Version });
        events.HasIndex(row => new { row.DocumentId, row.AssertionId, row.OperationId }).IsUnique();
        events.HasOne<CandidateReviewSnapshot>().WithMany(row => row.Decisions)
            .HasForeignKey(row => new { row.DocumentId, row.AssertionId }).OnDelete(DeleteBehavior.Restrict);
        events.HasOne<WorkspaceUser>().WithMany().HasForeignKey(row => row.ActorId).OnDelete(DeleteBehavior.Restrict);

        events.Property(row => row.AssertionId).HasMaxLength(Policy.ReviewDigestLength);
        events.Property(row => row.Fingerprint).HasMaxLength(Policy.ReviewDigestLength);
        events.Property(row => row.Action).HasMaxLength(Policy.MaxReviewAction);
        events.Property(row => row.CorrectedValue).HasMaxLength(Policy.MaxCandidateValue);
        events.Property(row => row.CorrectedUnit).HasMaxLength(Policy.MaxReviewUnit);
        events.Property(row => row.Reason).HasMaxLength(Policy.MaxReviewReason);
    }
}
