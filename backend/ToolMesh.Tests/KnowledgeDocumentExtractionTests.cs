using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using ToolMesh.Application;
using ToolMesh.Application.Interfaces;
using ToolMesh.Infrastructure.Knowledge;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.Fonts.Standard14Fonts;
using UglyToad.PdfPig.Writer;
using OpenXmlDocument = DocumentFormat.OpenXml.Wordprocessing.Document;
using PdfPageSize = UglyToad.PdfPig.Content.PageSize;

namespace ToolMesh.Tests;

public sealed class KnowledgeDocumentExtractionTests
{
    [Fact]
    public void Extract_reads_text_from_pdf_pages()
    {
        var builder = new PdfDocumentBuilder();
        var font = builder.AddStandard14Font(Standard14Font.Helvetica);
        var page = builder.AddPage(PdfPageSize.A4);
        page.AddText("ToolMesh searchable PDF", 12, new PdfPoint(25, 700), font);
        using var content = new MemoryStream(builder.Build());

        var text = new DocumentTextExtractor().Extract("application/pdf", content);

        Assert.Contains("ToolMesh", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Extract_reads_text_from_docx_paragraphs()
    {
        using var content = new MemoryStream();
        using (var document = WordprocessingDocument.Create(
                   content,
                   WordprocessingDocumentType.Document,
                   autoSave: true))
        {
            var mainPart = document.AddMainDocumentPart();
            mainPart.Document = new OpenXmlDocument(
                new Body(
                    new Paragraph(
                        new Run(
                            new Text("ToolMesh searchable Word document")))));
            mainPart.Document.Save();
        }

        content.Position = 0;
        var text = new DocumentTextExtractor().Extract(
            "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
            content);

        Assert.Contains("ToolMesh searchable Word document", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Extract_rejects_text_files_over_the_processing_limit()
    {
        using var content = new MemoryStream(
            System.Text.Encoding.UTF8.GetBytes(
                new string('x', KnowledgeIngestionService.MaximumExtractedTextCharacters + 1)));

        var exception = Assert.Throws<DocumentTextExtractionException>(
            () => new DocumentTextExtractor().Extract("text/plain", content));

        Assert.Contains("2,000,000-character", exception.Message, StringComparison.Ordinal);
    }
}
