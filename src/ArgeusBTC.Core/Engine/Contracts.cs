using ArgeusBTC.Core.Safety;

namespace ArgeusBTC.Core.Engine;

public enum KernelKind
{
    Scalar,
    Midstate,
    Avx2,
    ShaNi,
}

public sealed record EngineCapabilities(bool IsAvailable, IReadOnlyList<KernelKind> SupportedKernels, string Status);

public sealed record MiningSessionOptions(KernelKind Kernel, int Workers, int CpuCapPercent);

/// <summary>Counters are kept distinct: a candidate is not a submitted, accepted or paid share.</summary>
public sealed record MiningStats(
    double HashesPerSecond,
    ulong HashesCompleted,
    ulong Candidates,
    ulong Submitted,
    ulong Accepted,
    ulong Rejected,
    TimeSpan Elapsed);

public interface IMiningEngine
{
    EngineCapabilities Capabilities { get; }

    Task StartAsync(MiningSessionOptions options, CancellationToken cancellationToken);

    Task StopAsync();
}

public interface ITemperatureProvider
{
    string Name { get; }

    TemperatureReading? TryRead();
}

public interface IPowerStatusProvider
{
    bool? IsOnAcPower();
}

public enum PoolConnectionState
{
    Disconnected,
    Connecting,
    Subscribed,
    Authorized,
    Failed,
}

public interface IPoolClient
{
    PoolConnectionState State { get; }

    Task TestConnectionAsync(Pool.PoolEndpoint endpoint, CancellationToken cancellationToken);
}

public sealed class PreviewMiningEngine : IMiningEngine
{
    public EngineCapabilities Capabilities { get; } = new(false, [], "Motor no implementado (vista previa de interfaz)");

    public Task StartAsync(MiningSessionOptions options, CancellationToken cancellationToken) =>
        throw new NotSupportedException(Capabilities.Status);

    public Task StopAsync() => Task.CompletedTask;
}

public sealed class PreviewTemperatureProvider : ITemperatureProvider
{
    public string Name => "Sin proveedor";

    public TemperatureReading? TryRead() => null;
}

public sealed class PreviewPowerStatusProvider : IPowerStatusProvider
{
    public bool? IsOnAcPower() => null;
}

public sealed class PreviewPoolClient : IPoolClient
{
    public PoolConnectionState State => PoolConnectionState.Disconnected;

    public Task TestConnectionAsync(Pool.PoolEndpoint endpoint, CancellationToken cancellationToken) =>
        throw new NotSupportedException("Cliente Stratum no implementado (vista previa de interfaz)");
}
