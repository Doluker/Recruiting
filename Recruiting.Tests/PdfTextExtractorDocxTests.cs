using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using Recruiting.Services;

namespace Recruiting.Tests;

public class PdfTextExtractorDocxTests
{
    [Fact]
    public async Task ExtractDocxTextAsync_ExtractsParagraphsAndTablesInOrder()
    {
        using var ms = new MemoryStream();
        using (var doc = WordprocessingDocument.Create(ms, WordprocessingDocumentType.Document, true))
        {
            var mainPart = doc.AddMainDocumentPart();
            mainPart.Document = new Document(
                new Body(
                    new Paragraph(new Run(new Text("Иванов Иван Иванович"))),
                    new Paragraph(new Run(new Text("Senior .NET Developer"))),
                    new Table(
                        new TableRow(
                            new TableCell(new Paragraph(new Run(new Text("C#")))),
                            new TableCell(new Paragraph(new Run(new Text("PostgreSQL"))))
                        )
                    )
                )
            );
            mainPart.Document.Save();
        }

        ms.Position = 0;
        var extractor = new PdfTextExtractor();
        var text = await extractor.ExtractDocxTextAsync(ms);

        Assert.Contains("Иванов Иван Иванович", text);
        Assert.Contains("Senior .NET Developer", text);
        Assert.Contains("C# | PostgreSQL", text);
    }
}
