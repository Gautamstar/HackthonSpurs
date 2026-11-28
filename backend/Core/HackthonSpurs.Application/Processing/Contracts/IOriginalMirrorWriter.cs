namespace HackthonSpurs.Application.Processing;

public interface IOriginalMirrorWriter
{
    /// <summary>Return true only after a verified upload of claim is acknowledged; ct bounds the attempt.</summary>
    Task<bool> TryCopyAsync(OriginalMirrorClaim claim, CancellationToken ct);
}
