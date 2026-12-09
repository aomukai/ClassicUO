// SPDX-License-Identifier: BSD-2-Clause
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using ClassicUO.Game.Scenes;
using Sanctuary;

namespace ClassicUO.Game;

internal static class CompanionChatClient
{
    internal sealed record Context(uint Speaker, CompanionChatCharacter Character, byte Tier, string WorldId,
        string Location, string Facts);
    internal sealed record Message(string role, string text);
    internal sealed record Result(string Text = null, string Error = null, bool Finished = false);

    private static readonly string _python = Environment.GetEnvironmentVariable("SANCTUARY_CHAT_PYTHON");
    private static readonly string _root = Environment.GetEnvironmentVariable("SANCTUARY_CHAT_ROOT");
    private static readonly string _settings = Environment.GetEnvironmentVariable("SANCTUARY_CHAT_CONFIG");
    private static readonly Dictionary<string, Task<Result>> _reports = new();

    internal static bool Enabled => !string.IsNullOrEmpty(_python) && !string.IsNullOrEmpty(_root)
        && !string.IsNullOrEmpty(_settings);

    internal static string[] Scope(World world, Context context) =>
    [
        context.WorldId,
        LoginScene.Account?.ToLowerInvariant() ?? "unknown",
        world.Player.Serial.ToString()
    ];

    internal static string HistoryKey(string[] scope, Context context) =>
        JsonSerializer.Serialize(new { scope, context.Character });

    internal static Task<Result> Reply(Context context, string[] scope, string session, Message[] transcript,
        string message, CancellationToken cancellation) => Request(context, scope, session, transcript, "reply",
        message, cancellation);

    internal static void Finish(Context context, string[] scope, string session, Message[] transcript)
    {
        string key = HistoryKey(scope, context);
        if (transcript.Length == 0 || _reports.TryGetValue(key, out var pending) && !pending.IsCompleted)
            return;
        _reports[key] = Request(context, scope, session, transcript, "finish", null, CancellationToken.None);
    }

    internal static bool Processing(string key) => _reports.TryGetValue(key, out var task) && !task.IsCompleted;

    internal static bool TakeMemoryFailure(string key)
    {
        if (!_reports.TryGetValue(key, out var task) || !task.IsCompleted)
            return false;
        _reports.Remove(key);
        return task.Status != TaskStatus.RanToCompletion || task.Result.Error != null;
    }

    private static Task<Result> Request(Context context, string[] scope, string session, Message[] transcript,
        string operation, string message, CancellationToken cancellation)
    {
        string language = SanctuaryLocalization.Locale switch { "de" => "DEU", "ja" => "JPN", _ => "ENU" };
        return Task.Run(() => RequestAsync(JsonSerializer.Serialize(new
        {
            operation, scope, session, language, character = (byte)context.Character, tier = context.Tier,
            location = context.Location, facts = context.Facts, transcript, message
        }), cancellation));
    }

    private static async Task<Result> RequestAsync(string payload, CancellationToken cancellation)
    {
        if (cancellation.IsCancellationRequested)
            return new(Error: "Request cancelled.");
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        timeout.CancelAfter(TimeSpan.FromSeconds(150));
        var start = new ProcessStartInfo(_python)
        {
            WorkingDirectory = _root, UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
            StandardInputEncoding = new UTF8Encoding(false)
        };
        start.ArgumentList.Add("-m");
        start.ArgumentList.Add("tools.companion_live");
        start.Environment["PYTHONUTF8"] = "1";
        try
        {
            using var process = Process.Start(start);
            if (process == null)
                return new(Error: "Sanctuary could not start the AI service.");
            using var stop = timeout.Token.Register(() =>
            {
                try
                {
                    if (!process.HasExited)
                        process.Kill(entireProcessTree: true);
                }
                catch (InvalidOperationException) { }
                catch (System.ComponentModel.Win32Exception) { }
            });
            var output = process.StandardOutput.ReadToEndAsync(timeout.Token);
            var diagnostics = process.StandardError.ReadToEndAsync(timeout.Token);
            await process.StandardInput.WriteAsync(payload.AsMemory(), timeout.Token).ConfigureAwait(false);
            process.StandardInput.Close();
            await process.WaitForExitAsync(timeout.Token).ConfigureAwait(false);
            await diagnostics.ConfigureAwait(false);
            using var document = JsonDocument.Parse(await output.ConfigureAwait(false));
            var reply = document.RootElement;
            return new(reply.TryGetProperty("text", out var text) ? text.GetString() : null,
                reply.TryGetProperty("error", out var error) ? error.GetString() : null,
                reply.TryGetProperty("finished", out var done) && done.ValueKind == JsonValueKind.True);
        }
        catch (OperationCanceledException)
        {
            return new(Error: cancellation.IsCancellationRequested ? "Request cancelled." : "The AI service took too long to reply.");
        }
        catch (Exception error) when (error is IOException or JsonException or InvalidOperationException
            or System.ComponentModel.Win32Exception or UnauthorizedAccessException)
        {
            return new(Error: "Sanctuary could not complete the AI request. Check the service in the launcher.");
        }
    }
}
