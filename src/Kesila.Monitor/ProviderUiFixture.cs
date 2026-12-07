#if PROVIDER_UI_TEST
using Kesila.Codex;
using Kesila.Providers;

namespace Kesila.Monitor;

internal static class ProviderUiFixture
{
    public static readonly ProviderDescriptor Descriptor = new("fixture", "Test provider",
        (ProviderWindow[])[new("day", "Daily quota", "1D", TimeSpan.FromDays(1)),
            new("month", "Monthly quota", "1M", TimeSpan.FromDays(30)),
            new("quarter", "Quarterly quota", "3M", TimeSpan.FromDays(90))], ProviderCapabilities.None);

    public static ProviderSnapshot Snapshot()
    {
        var now = DateTimeOffset.UtcNow;
        return new(Descriptor.Id, ConnectionStatus.Demo, now, new Dictionary<string, Limit?>
        {
            ["day"] = new(40, now.AddHours(8)), ["month"] = new(52, now.AddDays(8)), ["quarter"] = new(82, now.AddDays(42))
        }, Descriptor.Windows.Select(window => window.Id).ToArray());
    }
}
#endif
