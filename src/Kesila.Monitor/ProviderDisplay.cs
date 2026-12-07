using Kesila.Codex;
using Kesila.Providers;

namespace Kesila.Monitor;

internal sealed record ProviderDisplay(ProviderDescriptor Provider, ProviderSnapshot Snapshot)
{
    public ConnectionStatus Status => Snapshot.Status;
    public DateTimeOffset? Updated => Snapshot.Updated;
    public string? Source => Snapshot.Source;
    public Limit? Limit(ProviderWindow window) => Snapshot.Limit(window.Id);
    public Limit? Limit(int index) => index < Provider.Windows.Count ? Limit(Provider.Windows[index]) : null;
    public string Label(int index) => index < Provider.Windows.Count ? Loc.T(Provider.Windows[index].ShortName) : "";
}
