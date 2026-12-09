using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;
using Microsoft.Extensions.Time.Testing;
using Vion.Cli.Bus;
using Vion.Cli.Derived;
using Vion.Cli.Infrastructure;

namespace Vion.Cli.Test.TestHelpers
{
    /// <summary>
    ///     What one run of the tool produced: the exit code and both streams, whole; standard output also as the bytes the
    ///     process wrote, which <see cref="Out" /> is the UTF-8 reading of.
    /// </summary>
    internal sealed record CliRun(int ExitCode, string Out, string Error)
    {
        public byte[] OutBytes { get; init; } = [];
    }

    internal sealed class FakeConsoleShape : IConsoleShape
    {
        public FakeConsoleShape(bool isInputTerminal, bool isErrorTerminal, bool isOutputTerminal = false)
        {
            IsInputTerminal = isInputTerminal;
            IsErrorTerminal = isErrorTerminal;
            IsOutputTerminal = isOutputTerminal;
        }

        public bool IsInputTerminal { get; }

        public bool IsOutputTerminal { get; }

        public bool IsErrorTerminal { get; }

        public int OutputWidth
        {
            get => 80;
        }
    }

    /// <summary>Runs the tool in-process through the one composition root, with fakes behind every seam.</summary>
    internal static class Tool
    {
        public const string Tenant = "11111111-1111-1111-1111-111111111111";

        public const string Id = "22222222-2222-2222-2222-222222222222";

        public const string Token = "test-token";

        public static async Task<CliRun> RunAsync(HttpMessageHandler handler,
                                                  IReadOnlyList<string> args,
                                                  string? stdin = null,
                                                  bool inputTerminal = false,
                                                  IDictionary<string, string?>? environment = null,
                                                  string? home = null,
                                                  IReadOnlyList<Operation>? operations = null,
                                                  FakeTimeProvider? time = null,
                                                  Func<Uri, bool>? openBrowser = null,
                                                  bool errorTerminal = false,
                                                  string version = "0.0.0-test",
                                                  System.Threading.CancellationToken cancellationToken = default,
                                                  IBroker? broker = null,
                                                  IReadOnlyList<Channel>? channels = null,
                                                  string? executablePath = null,
                                                  string? platform = "linux-musl-x64",
                                                  bool outputTerminal = false)
        {
            // Standard output as production composes it: one byte stream under a UTF-8 writer.
            using var bytes = new MemoryStream();
            using var output = new StreamWriter(bytes, new UTF8Encoding(false)) { AutoFlush = true };
            var error = new StringWriter();
            var services = new CliServices(handler,
                                           output,
                                           bytes,
                                           error,
                                           new StringReader(stdin ?? ""),
                                           home ?? Path.Combine(Path.GetTempPath(), "vion-cli-test-unused"),
                                           new Dictionary<string, string?>(environment ?? new Dictionary<string, string?>(), StringComparer.Ordinal),
                                           time ?? new FakeTimeProvider(),
                                           new FakeConsoleShape(inputTerminal, errorTerminal, outputTerminal),
                                           openBrowser ?? (_ => true),
                                           version,
                                           broker ?? new RecordingBroker(),
                                           executablePath,
                                           platform);
            var exitCode = await VionCli.RunAsync(args, services, operations, channels, cancellationToken);
            await output.FlushAsync(System.Threading.CancellationToken.None);
            var written = bytes.ToArray();
            return new CliRun(exitCode, Encoding.UTF8.GetString(written), error.ToString()) { OutBytes = written };
        }

        /// <summary>
        ///     Runs the tool while advancing the fake clock, for a command that waits on it — the device-code poll — until
        ///     it ends; a run that outlives the budget is a hang the test reports.
        /// </summary>
        public static async Task<CliRun> RunAdvancingAsync(FakeTimeProvider time, Func<Task<CliRun>> run, int maxSeconds = 3600)
        {
            var task = run();
            for (var seconds = 0; !task.IsCompleted && seconds < maxSeconds; seconds++)
            {
                await Task.Delay(1);
                time.Advance(TimeSpan.FromSeconds(1));
            }

            Assert.IsTrue(task.IsCompleted, $"the run did not end within {maxSeconds} advanced seconds");
            return await task;
        }

        /// <summary>The arguments every call against the fake API shares: the environment and the token on standard input.</summary>
        public static string[] OnTest(params string[] args)
        {
            return [.. args, "--env", "test", "--token", "-"];
        }

        /// <summary>A token with the shape of a JWT and the payload given, minted by the test: nothing validates it.</summary>
        public static string Jwt(string payloadJson)
        {
            static string Encode(string text)
            {
                return Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(text)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
            }

            return $"{Encode("""{"alg":"none"}""")}.{Encode(payloadJson)}.sig";
        }
    }
}