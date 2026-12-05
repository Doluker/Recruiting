using System.Text;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using Recruiting.Interfaces;
using UglyToad.PdfPig;

namespace Recruiting.Services
{
    public class PdfTextExtractor : IPdfTextExtractor
    {
        public Task<string> ExtractTextAsync(Stream pdfStream, CancellationToken ct = default)
        {
            ArgumentNullException.ThrowIfNull(pdfStream);
            ct.ThrowIfCancellationRequested();

            if (pdfStream.CanSeek && pdfStream.Position != 0)
            {
                pdfStream.Position = 0;
            }

            var sb = new StringBuilder();
            using var document = PdfDocument.Open(pdfStream);

            foreach (var page in document.GetPages())
            {
                ct.ThrowIfCancellationRequested();

                var words = page.GetWords().ToList();
                if (words.Count == 0)
                {
                    continue;
                }

                // Группируем слова по высоте Y (с погрешностью в 3 пункта для одной строки)
                // и сортируем внутри строки по координате X (слева направо).
                var lines = words
                    .GroupBy(w => Math.Round(w.BoundingBox.Bottom / 3.0) * 3.0)
                    .OrderByDescending(g => g.Key)
                    .Select(g => string.Join(" ", g.OrderBy(w => w.BoundingBox.Left).Select(w => w.Text)));

                foreach (var line in lines)
                {
                    if (!string.IsNullOrWhiteSpace(line))
                    {
                        sb.AppendLine(line);
                    }
                }

                sb.AppendLine();
            }

            return Task.FromResult(sb.ToString().Trim());
        }

        public Task<string> ExtractDocxTextAsync(Stream docxStream, CancellationToken ct = default)
        {
            ArgumentNullException.ThrowIfNull(docxStream);
            ct.ThrowIfCancellationRequested();

            if (docxStream.CanSeek && docxStream.Position != 0)
            {
                docxStream.Position = 0;
            }

            using var wordDoc = WordprocessingDocument.Open(docxStream, false);
            var body = wordDoc.MainDocumentPart?.Document?.Body;
            if (body is null)
            {
                return Task.FromResult(string.Empty);
            }

            var sb = new StringBuilder();
            foreach (var element in body.Elements())
            {
                ct.ThrowIfCancellationRequested();

                if (element is Paragraph paragraph)
                {
                    var line = paragraph.InnerText.Trim();
                    if (!string.IsNullOrWhiteSpace(line))
                    {
                        sb.AppendLine(line);
                    }
                }
                else if (element is Table table)
                {
                    foreach (var row in table.Elements<TableRow>())
                    {
                        var cells = row.Elements<TableCell>()
                            .Select(c => c.InnerText.Trim())
                            .Where(t => !string.IsNullOrWhiteSpace(t));
                        var rowText = string.Join(" | ", cells);
                        if (!string.IsNullOrWhiteSpace(rowText))
                        {
                            sb.AppendLine(rowText);
                        }
                    }
                }
            }

            return Task.FromResult(sb.ToString().Trim());
        }
    }
}
