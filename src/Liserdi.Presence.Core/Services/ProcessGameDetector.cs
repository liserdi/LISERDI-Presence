using System.ComponentModel;
using System.Diagnostics;
using Liserdi.Presence.Core.Models;

namespace Liserdi.Presence.Core.Services;

/// <summary>
/// Detects a game by process name and reads only ordinary Windows process metadata.
/// It does not inspect process memory, inject code, read game files, or capture network traffic.
/// </summary>
public sealed class ProcessGameDetector : IGameProcessDetector
{
    private readonly Dictionary<int, DateTimeOffset> _sessionStarts = [];

    public GameSessionSnapshot GetSnapshot(GameDefinition game, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(game);

        var running = FindFirstRunningProcess(game.ProcessNames);
        if (running is null)
        {
            _sessionStarts.Clear();
            return GameSessionSnapshot.NotRunning;
        }

        foreach (var oldProcessId in _sessionStarts.Keys.Where(id => id != running.Value.ProcessId).ToArray())
        {
            _sessionStarts.Remove(oldProcessId);
        }

        if (!_sessionStarts.TryGetValue(running.Value.ProcessId, out var startedAt))
        {
            startedAt = now;
            _sessionStarts[running.Value.ProcessId] = startedAt;
        }

        return new GameSessionSnapshot(
            IsRunning: true,
            ProcessName: running.Value.ProcessName,
            ProcessId: running.Value.ProcessId,
            StartedAt: startedAt,
            WindowTitle: running.Value.WindowTitle);
    }

    private static (string ProcessName, int ProcessId, string? WindowTitle)? FindFirstRunningProcess(
        IEnumerable<string> processNames)
    {
        foreach (var name in processNames)
        {
            Process[] processes;
            try
            {
                processes = Process.GetProcessesByName(name);
            }
            catch (InvalidOperationException)
            {
                continue;
            }
            catch (Win32Exception)
            {
                continue;
            }

            try
            {
                foreach (var process in processes)
                {
                    try
                    {
                        if (!process.HasExited)
                        {
                            return (
                                process.ProcessName ?? name,
                                process.Id,
                                process.MainWindowTitle);
                        }
                    }
                    catch (InvalidOperationException)
                    {
                        // The game may exit while the process list is being checked.
                    }
                    catch (Win32Exception)
                    {
                        // An inaccessible process is ignored; no elevated access is requested.
                    }
                }
            }
            finally
            {
                foreach (var process in processes)
                {
                    process.Dispose();
                }
            }
        }

        return null;
    }
}
