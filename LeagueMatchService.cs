using GameOasis.Shared.LocalApplications;

namespace OasisChess;

internal static class LeagueMatchService
{
    public static async Task<LeagueGameResult> Play(LeagueGameRequest request, CancellationToken stop)
    {
        static EngineSpec Engine(LeaguePlayer player) =>
            new(player.Name, player.Executable, player.Arguments, player.WorkingDirectory, player.Options);

        var match = new LocalMatch(new(Engine(request.First), Engine(request.Second),
            OutputDirectory: request.RecordDirectory), leagueRecordDirectory: request.RecordDirectory);
        await using (match)
        {
            while (match.Result is null && match.RecordStorageError is null)
            {
                stop.ThrowIfCancellationRequested();
                match.Tick();
                await Task.Delay(20, stop);
            }
        }

        if (match.RecordStorageError is { } error)
            return new(null, null, error, FileOperationFailed: true);

        var result = match.Result switch
        {
            "1-0" => LeagueOutcome.FirstWin,
            "0-1" => LeagueOutcome.SecondWin,
            "1/2-1/2" => LeagueOutcome.Draw,
            _ => (LeagueOutcome?)null,
        };
        return new(result, Path.Combine(match.DirectoryPath, "game.pgn"), result is null ? match.Termination : null);
    }
}
