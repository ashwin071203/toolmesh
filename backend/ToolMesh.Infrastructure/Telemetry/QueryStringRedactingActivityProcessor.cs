using System.Diagnostics;
using OpenTelemetry;

namespace ToolMesh.Infrastructure.Telemetry;

public sealed class QueryStringRedactingActivityProcessor : BaseProcessor<Activity>
{
    public override void OnEnd(Activity activity)
    {
        activity.SetTag("url.full", null);
        activity.SetTag("url.query", null);
        activity.SetTag("http.url", null);
        activity.SetTag("http.target", null);
    }
}
