using Xunit;

namespace KasseAPI_Final.Tests;

/// <summary>
/// Serializes tests that snapshot process-wide Prometheus counters.
/// Other collections increment the same static counters and would otherwise race exact assertions.
/// </summary>
[CollectionDefinition("CoreMetrics", DisableParallelization = true)]
public sealed class CoreMetricsCollection;
