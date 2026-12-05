namespace Recruiting.Interfaces
{
    public interface IPdfTextExtractor
    {
        Task<string> ExtractTextAsync(Stream pdfStream, CancellationToken ct = default);
        Task<string> ExtractDocxTextAsync(Stream docxStream, CancellationToken ct = default);
    }
}
