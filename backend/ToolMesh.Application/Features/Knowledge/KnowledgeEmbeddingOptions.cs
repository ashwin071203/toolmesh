namespace ToolMesh.Application;

public sealed class KnowledgeEmbeddingOptions
{
    public string ModelId { get; set; } = "sentence-transformers/all-MiniLM-L6-v2";
    public int Dimensions { get; set; } = 384;

    /// <summary>
    /// Wire protocol of the embeddings endpoint: "tei" (text-embeddings-inference /embed,
    /// the local default) or "cloudflare" (Cloudflare Workers AI REST API).
    /// </summary>
    public string Protocol { get; set; } = "tei";
}
