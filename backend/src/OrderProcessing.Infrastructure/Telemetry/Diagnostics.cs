using System.Diagnostics;

namespace OrderProcessing.Infrastructure.Telemetry;

public static class Diagnostics
{
    public const string ActivitySourceName = "OrderProcessing";

    public static readonly ActivitySource ActivitySource = new(ActivitySourceName, "1.0.0");
}
