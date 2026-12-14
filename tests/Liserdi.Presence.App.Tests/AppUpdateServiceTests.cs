using Liserdi.Presence.App;
using Xunit;

namespace Liserdi.Presence.App.Tests;

public sealed class AppUpdateServiceTests
{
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
