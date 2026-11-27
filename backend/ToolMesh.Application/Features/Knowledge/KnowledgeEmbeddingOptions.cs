namespace ToolMesh.Application;

public sealed class KnowledgeEmbeddingOptions
{
    public string ModelId { get; set; } = "sentence-transformers/all-MiniLM-L6-v2";
    public int Dimensions { get; set; } = 384;
}
