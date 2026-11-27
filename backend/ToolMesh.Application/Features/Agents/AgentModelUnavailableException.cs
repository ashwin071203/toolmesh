namespace ToolMesh.Application;

public sealed class AgentModelUnavailableException(string message, Exception? innerException = null)
    : IOException(message, innerException);
