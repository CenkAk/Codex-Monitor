using Kesila.Codex;

namespace Kesila.Providers;

[Flags]
public enum ProviderCapabilities { None = 0, Refresh = 1, Reconnect = 2, PushUpdates = 4, ExecutableSelection = 8 }

public sealed record ProviderWindow(string Id, string Name, string ShortName, TimeSpan Duration);

public sealed record ProviderDescriptor(string Id, string Name, IReadOnlyList<ProviderWindow> Windows,
    ProviderCapabilities Capabilities);

public sealed record ProviderSnapshot(string ProviderId, ConnectionStatus Status, DateTimeOffset? Updated,
    IReadOnlyDictionary<string, Limit?> Windows, IReadOnlyList<string> CoveredWindows, string? Source = null)
{
    public ConnectionIssue Issue { get; init; }

    public Limit? Limit(string windowId) => Windows.GetValueOrDefault(windowId);

    public static ProviderSnapshot Empty(string providerId, ConnectionStatus status) =>
        new(providerId, status, null, new Dictionary<string, Limit?>(), []);
}

public interface IQuotaProvider
{
    Task RunAsync(Action<ProviderSnapshot> publish, CancellationToken stop);
    void Refresh();
    void Reconnect();
}

public sealed record ProviderRegistration(ProviderDescriptor Descriptor, Func<IQuotaProvider> Create);
