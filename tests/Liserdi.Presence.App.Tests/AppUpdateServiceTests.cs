using Liserdi.Presence.App;
using Xunit;

namespace Liserdi.Presence.App.Tests;

public sealed class AppUpdateServiceTests
{
    [Fact]
    public void FindFrameworkDependentAssetNeverSelectsSelfContainedFallback()
    {
        using var document = System.Text.Json.JsonDocument.Parse("""
            [
              { "name": "LISERDI-Presence.exe" },
              { "name": "LISERDI-Presence-Net10.exe" }
            ]
            """);

        var selected = AppUpdateService.FindFrameworkDependentAsset(document.RootElement);

        Assert.NotNull(selected);
        Assert.Equal("LISERDI-Presence-Net10.exe", selected.Value.GetProperty("name").GetString());
    }

    [Fact]
    public void FindFrameworkDependentAssetDoesNotAcceptOnlySelfContainedArtifact()
    {
        using var document = System.Text.Json.JsonDocument.Parse("""
            [
              { "name": "LISERDI-Presence.exe" }
            ]
            """);

        Assert.Null(AppUpdateService.FindFrameworkDependentAsset(document.RootElement));
    }

    [Fact]
    public void MissingDesktopRuntimeProvidesOfficialInstallInstructions()
    {
        var exception = Assert.Throws<InvalidOperationException>(
            () => AppUpdateService.EnsureDesktopRuntimeInstalled(runtimeInstalled: false));

        Assert.Contains(".NET 10 Desktop Runtime x64", exception.Message);
        Assert.Contains(AppUpdateService.DesktopRuntimeDownloadUrl, exception.Message);
    }

    [Fact]
    public void FormatReleaseNotesShowsOnlyWhatsNewAndIgnoresProductMetadataAndRequirements()
    {
        const string releaseBody = """
            LISERDI Presence v0.4.136 — Windows x64.

            ## Що нового
            - Оновлено іконку Discord: AION 2 показується окремо від емблеми класу.

            ## Важливо
            - Для автоматичного визначення AION 2 потрібен Npcap.
            - Потрібен .NET 10 Desktop Runtime x64.
            - Перед встановленням файл перевіряється за SHA-256.
            """;

        var result = AppUpdateService.FormatReleaseNotes(releaseBody);

        Assert.Equal(
            "• Оновлено іконку Discord: AION 2 показується окремо від емблеми класу.",
            result);
        Assert.DoesNotContain("Windows x64", result);
        Assert.DoesNotContain("0.4.136", result);
        Assert.DoesNotContain("Npcap", result);
        Assert.DoesNotContain(".NET", result);
        Assert.DoesNotContain("SHA-256", result);
    }

    [Fact]
    public void FormatReleaseNotesShowsAtMostThreeBulletsAndLimitsTheirLength()
    {
        var releaseBody = """
            ## Що нового
            - {0}
            - Друга коротка зміна.
            - Третя коротка зміна.
            - Четверта зміна не повинна потрапити у вікно.

            ## Важливо
            - Системні вимоги не показуються.
            """.Replace("{0}", new string('А', 200), StringComparison.Ordinal);

        var result = AppUpdateService.FormatReleaseNotes(releaseBody);
        var lines = result.Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);

        Assert.Equal(3, lines.Length);
        Assert.All(lines, line => Assert.InRange(line.Length, 3, 142));
        Assert.DoesNotContain("Четверта зміна", result);
        Assert.DoesNotContain("Системні вимоги", result);
    }


    [Fact]
    public void ParseRecentReleaseHistoryKeepsFiveNewestUniqueStableReleases()
    {
        var releases = Enumerable.Range(0, 8)
            .Select(index => new
            {
                tag_name = $"v0.4.{150 - index}",
                published_at = DateTimeOffset.Parse("2026-12-15T17:00:00Z").AddMinutes(-index),
                draft = false,
                prerelease = index == 6,
                body = index is 1 or 2
                    ? "## Що нового" + Environment.NewLine + "- Однакова зміна."
                    : $"## Що нового{Environment.NewLine}- Зміна релізу {150 - index}."
            })
            .Append(new
            {
                tag_name = "v0.4.130",
                published_at = DateTimeOffset.Parse("2026-12-14T17:00:00Z"),
                draft = true,
                prerelease = false,
                body = "## Що нового" + Environment.NewLine + "- Чернетка не має показуватися."
            });

        var json = System.Text.Json.JsonSerializer.Serialize(releases);
        var history = AppUpdateService.ParseRecentReleaseHistory(json, maximumEntries: 5);

        Assert.Equal(5, history.Count);
        Assert.Equal(new[] { 150, 149, 147, 146, 145 },
            history.Select(item => item.Version.Build));
        Assert.DoesNotContain(history, item =>
            item.ReleaseNotes.Contains("Чернетка", StringComparison.Ordinal));
        Assert.All(history, item => Assert.False(string.IsNullOrWhiteSpace(item.ReleaseNotes)));
    }

    [Fact]
    public void FormatReleaseNotesReturnsHelpfulFallbackWhenNoHighlightsExist()
    {
        const string releaseBody = """
            LISERDI Presence v0.4.200 — Windows x64.

            ## Важливо
            - Потрібен Npcap.
            """;

        Assert.Equal(
            "Короткий опис змін не додано.",
            AppUpdateService.FormatReleaseNotes(releaseBody));
    }
}
