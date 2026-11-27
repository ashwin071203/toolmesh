using System.Text;
using System.Xml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using ToolMesh.Application;
using ToolMesh.Application.Interfaces;
using UglyToad.PdfPig;
using UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor;

namespace ToolMesh.Infrastructure.Knowledge;

public sealed class DocumentTextExtractor : IDocumentTextExtractor
{
    public string Extract(string contentType, Stream content)
    {
        try
        {
            return contentType switch
            {
                "application/pdf" => ExtractPdf(content),
                "application/vnd.openxmlformats-officedocument.wordprocessingml.document" => ExtractDocx(content),
                "text/plain" or "text/markdown" => ExtractText(content),
                _ => throw new DocumentTextExtractionException("The document format is not supported."),
            };
        }
        catch (DocumentTextExtractionException)
        {
            throw;
        }
        catch (Exception exception) when (
            exception is IOException ||
            exception is ArgumentException ||
            exception is FormatException ||
            exception is OpenXmlPackageException ||
            exception is XmlException ||
            exception.GetType().Namespace?.StartsWith("UglyToad.PdfPig", StringComparison.Ordinal) == true)
        {
            throw new DocumentTextExtractionException("The document could not be parsed.", exception);
        }
    }

    private static string ExtractPdf(Stream content)
    {
        using var document = PdfDocument.Open(content);
        if (document.NumberOfPages > 1000)
        {
            throw new DocumentTextExtractionException("The PDF exceeds the 1,000-page processing limit.");
        }

        var text = new StringBuilder();
        foreach (var page in document.GetPages())
        {
            if (text.Length > 0)
            {
                AppendBounded(text, "\n");
            }

            AppendBounded(text, ContentOrderTextExtractor.GetText(page));
        }

        return text.ToString();
    }

    private static string ExtractDocx(Stream content)
    {
        using var document = WordprocessingDocument.Open(content, false);
        var body = document.MainDocumentPart?.Document?.Body
            ?? throw new DocumentTextExtractionException("The Word document has no readable body.");
        var extracted = new StringBuilder();
        foreach (var paragraph in body.Descendants<Paragraph>())
        {
            foreach (var text in paragraph.Descendants<Text>())
            {
                AppendBounded(extracted, text.Text);
            }

            AppendBounded(extracted, "\n");
        }

        return extracted.ToString();
    }

    private static string ExtractText(Stream content)
    {
        using var reader = new StreamReader(
            content,
            new System.Text.UTF8Encoding(false, true),
            detectEncodingFromByteOrderMarks: true,
            leaveOpen: true);
        var text = new StringBuilder();
        var buffer = new char[8_192];
        int charactersRead;
        while ((charactersRead = reader.Read(buffer, 0, buffer.Length)) > 0)
        {
            AppendBounded(text, new string(buffer, 0, charactersRead));
        }

        return text.ToString();
    }

    private static void AppendBounded(StringBuilder destination, string value)
    {
        if (value.Length > KnowledgeIngestionService.MaximumExtractedTextCharacters - destination.Length)
        {
            throw new DocumentTextExtractionException(
                "The extracted document text exceeds the 2,000,000-character processing limit.");
        }

        destination.Append(value);
    }
}
