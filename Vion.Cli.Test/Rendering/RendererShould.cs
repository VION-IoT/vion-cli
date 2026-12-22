using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Vion.Cli.Test.TestHelpers;

namespace Vion.Cli.Test.Rendering
{
    /// <summary>What reaches each stream, in both modes, for an answer and for an error; and the exit code each ends with.</summary>
    [TestClass]
    public class RendererShould
    {
        private const string List =
            """{ "items": [ { "id": "a", "name": "one", "meta": { "permissions": [] } }, { "id": "b", "name": "two", "meta": { "permissions": [] } } ], "nextCursor": "abc" }""";

        private const string RefusedForSeveralRecords =
            """{ "statusCode": "Conflict", "message": "Not deployed.", "problems": [ { "code": "Offline", "message": "The gateway is offline.", "targetId": "11111111-1111-1111-1111-111111111111" }, { "code": "Outdated", "message": "The gateway is outdated.", "targetId": "22222222-2222-2222-2222-222222222222" }, { "code": "Empty", "message": "Nothing to deploy." } ] }""";

        [TestMethod]
        [TestProperty("spec", "AC-CLI-003.1")]
        public async Task WriteResponseBodyAloneToStandardOutputInJsonMode()
        {
            // Arrange
            using var handler = RecordingHandler.Json(200, List, response => response.Headers.Add("Idempotency-Replayed", "true"));

            // Act
            var run = await Tool.RunAsync(handler, ListArgs("--json"), Tool.Token);

            // Assert
            Assert.AreEqual(0, run.ExitCode, run.Error);
            Assert.IsTrue(JsonNode.DeepEquals(JsonNode.Parse(List), JsonNode.Parse(run.Out)), run.Out);
            StringAssert.Contains(run.Error, "replayed");
            Assert.IsFalse(run.Out.Contains("replayed", System.StringComparison.Ordinal), run.Out);
        }

        [TestMethod]
        [TestProperty("spec", "AC-CLI-003.1")]
        public async Task WriteErrorObjectToStandardOutputInJsonMode()
        {
            // Arrange
            using var handler = RecordingHandler.Json(403, """{ "statusCode": "Forbidden", "message": "No.", "requiredPermissions": ["Project.Read"] }""");

            // Act
            var run = await Tool.RunAsync(handler, ListArgs("--json"), Tool.Token);

            // Assert
            Assert.AreEqual(1, run.ExitCode);
            var error = JsonNode.Parse(run.Out)!["error"]!;
            Assert.AreEqual(403, error["status"]!.GetValue<int>());
            Assert.AreEqual("No.", error["message"]!.GetValue<string>());
            Assert.AreEqual("", run.Error);
        }

        [TestMethod]
        [TestProperty("spec", "AC-CLI-003.1")]
        public async Task WriteUsageRefusalAsErrorObjectInJsonMode()
        {
            // Arrange
            using var handler = RecordingHandler.Json(200, List);

            // Act
            var run = await Tool.RunAsync(handler, Tool.OnTest("tenant", "edge-gateway", "list", "--json"), Tool.Token);

            // Assert
            Assert.AreEqual(2, run.ExitCode);
            StringAssert.Contains(JsonNode.Parse(run.Out)!["error"]!["message"]!.GetValue<string>(), "--tenant");
            Assert.AreEqual("", run.Error);
        }

        [TestMethod]
        [TestProperty("spec", "AC-CLI-003.2")]
        public async Task ProjectRowsToFieldsInJsonMode()
        {
            // Arrange
            using var handler = RecordingHandler.Json(200, List);

            // Act
            var run = await Tool.RunAsync(handler, ListArgs("--json", "--fields", "name,meta.permissions"), Tool.Token);

            // Assert
            var document = JsonNode.Parse(run.Out)!;
            Assert.AreEqual("""{"name":"one","meta.permissions":[]}""", document["items"]![0]!.ToJsonString());
            Assert.AreEqual("abc", document["nextCursor"]!.GetValue<string>());
        }

        [TestMethod]
        [TestProperty("spec", "AC-CLI-003.2")]
        public async Task ProjectObjectToFieldsInTableMode()
        {
            // Arrange
            using var handler = RecordingHandler.Json(200, """{ "id": "a", "name": "one", "state": "ok" }""");

            // Act
            var run = await Tool.RunAsync(handler,
                                          Tool.OnTest("tenant",
                                                      "edge-gateway",
                                                      "update",
                                                      "--tenant",
                                                      Tool.Tenant,
                                                      "--id",
                                                      Tool.Id,
                                                      "-f",
                                                      "name=one",
                                                      "--if-match",
                                                      "1",
                                                      "--fields",
                                                      "name"),
                                          Tool.Token);

            // Assert
            Assert.AreEqual(0, run.ExitCode, run.Error);
            StringAssert.Contains(run.Out, "name");
            StringAssert.Contains(run.Out, "one");
            Assert.IsFalse(run.Out.Contains("state", System.StringComparison.Ordinal), run.Out);
        }

        [TestMethod]
        [TestProperty("spec", "AC-CLI-003.2")]
        [DataRow("""{ "items": [ { "name": "one", "meta": { "version": 7 } } ] }""", DisplayName = "items in an envelope")]
        [DataRow("""[ { "name": "one", "meta": { "version": 7 } } ]""", DisplayName = "a bare array")]
        public async Task FillColumnOfDottedFieldInTableMode(string answer)
        {
            // Arrange
            using var handler = RecordingHandler.Json(200, answer);

            // Act
            var run = await Tool.RunAsync(handler, ListArgs("--fields", "name,meta.version"), Tool.Token);

            // Assert
            Assert.AreEqual(0, run.ExitCode, run.Error);
            var row = run.Out.ReplaceLineEndings("\n").Split('\n').Single(line => line.Contains("one", System.StringComparison.Ordinal));
            CollectionAssert.AreEqual(new[] { "one", "7" }, row.Split(' ', System.StringSplitOptions.RemoveEmptyEntries), run.Out);
        }

        [TestMethod]
        [TestProperty("spec", "AC-CLI-003.3")]
        public async Task RenderListAsRowsWithoutMetaAndReportNextCursor()
        {
            // Arrange
            using var handler = RecordingHandler.Json(200, List);

            // Act
            var run = await Tool.RunAsync(handler, ListArgs(), Tool.Token);

            // Assert
            Assert.AreEqual(0, run.ExitCode, run.Error);
            StringAssert.Contains(run.Out, "id");
            StringAssert.Contains(run.Out, "name");
            StringAssert.Contains(run.Out, "one");
            StringAssert.Contains(run.Out, "two");
            Assert.IsFalse(run.Out.Contains("meta", System.StringComparison.Ordinal), run.Out);
            StringAssert.Contains(run.Error, "next cursor: abc");
        }

        [TestMethod]
        [TestProperty("spec", "AC-CLI-003.3")]
        public async Task RenderObjectAsKeyValueRows()
        {
            // Arrange
            using var handler = RecordingHandler.Json(200, """{ "id": "a", "nested": { "x": 1 } }""");

            // Act
            var run = await Tool.RunAsync(handler,
                                          Tool.OnTest("tenant",
                                                      "edge-gateway",
                                                      "update",
                                                      "--tenant",
                                                      Tool.Tenant,
                                                      "--id",
                                                      Tool.Id,
                                                      "-f",
                                                      "name=one",
                                                      "--if-match",
                                                      "1"),
                                          Tool.Token);

            // Assert
            Assert.AreEqual(0, run.ExitCode, run.Error);
            StringAssert.Contains(run.Out, "id");
            StringAssert.Contains(run.Out, "nested");
            StringAssert.Contains(run.Out, """{"x":1}""");
        }

        [TestMethod]
        [TestProperty("spec", "AC-CLI-003.4")]
        public async Task ReportErrorDetailsOnStandardError()
        {
            // Arrange
            using var handler = RecordingHandler.Json(412,
                                                      """{ "statusCode": "PreconditionFailed", "message": "The row moved.", "problems": [ { "code": "Stale", "message": "Version 3 is behind." } ], "requiredPermissions": ["Project.ManageDashboards"], "currentVersion": "4", "exceptionId": "9d3a" }""");

            // Act
            var run = await Tool.RunAsync(handler,
                                          Tool.OnTest("tenant",
                                                      "dashboard",
                                                      "update",
                                                      "--tenant",
                                                      Tool.Tenant,
                                                      "--id",
                                                      Tool.Id,
                                                      "-f",
                                                      "name=x",
                                                      "--if-match",
                                                      "3"),
                                          Tool.Token);

            // Assert
            Assert.AreEqual(1, run.ExitCode);
            StringAssert.Contains(run.Error, "error 412 PreconditionFailed: The row moved.");
            StringAssert.Contains(run.Error, "  - Stale: Version 3 is behind.");
            StringAssert.Contains(run.Error, "required permissions: Project.ManageDashboards");
            StringAssert.Contains(run.Error, "current version: 4");
            StringAssert.Contains(run.Error, "exception id: 9d3a");
            Assert.AreEqual("", run.Out);
        }

        [TestMethod]
        [TestProperty("spec", "AC-CLI-003.4")]
        public async Task ReportTargetOfEachProblemOnStandardError()
        {
            // Arrange
            using var handler = RecordingHandler.Json(409, RefusedForSeveralRecords);

            // Act
            var run = await Tool.RunAsync(handler, ListArgs(), Tool.Token);

            // Assert
            Assert.AreEqual(1, run.ExitCode);
            CollectionAssert.AreEqual(new[]
                                      {
                                          "error 409 Conflict: Not deployed.",
                                          "  - Offline: The gateway is offline. (target id: 11111111-1111-1111-1111-111111111111)",
                                          "  - Outdated: The gateway is outdated. (target id: 22222222-2222-2222-2222-222222222222)",
                                          "  - Empty: Nothing to deploy.",
                                      },
                                      run.Error.TrimEnd().ReplaceLineEndings("\n").Split('\n'),
                                      run.Error);
            Assert.AreEqual("", run.Out);
        }

        [TestMethod]
        [TestProperty("spec", "AC-CLI-003.4")]
        public async Task WriteTargetOfEachProblemInErrorObjectInJsonMode()
        {
            // Arrange
            using var handler = RecordingHandler.Json(409, RefusedForSeveralRecords);

            // Act
            var run = await Tool.RunAsync(handler, ListArgs("--json"), Tool.Token);

            // Assert
            Assert.AreEqual(1, run.ExitCode);
            Assert.AreEqual("""[{"code":"Offline","message":"The gateway is offline.","targetId":"11111111-1111-1111-1111-111111111111"},{"code":"Outdated","message":"The gateway is outdated.","targetId":"22222222-2222-2222-2222-222222222222"},{"code":"Empty","message":"Nothing to deploy."}]""",
                            JsonNode.Parse(run.Out)!["error"]!["problems"]!.ToJsonString());
        }

        [TestMethod]
        [TestProperty("spec", "AC-CLI-003.4")]
        public async Task ReportBodilessUnauthenticatedWithChallenge()
        {
            // Arrange
            using var handler = new RecordingHandler(_ =>
                                                     {
                                                         var response = new HttpResponseMessage(HttpStatusCode.Unauthorized);
                                                         response.Headers.WwwAuthenticate.Add(new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer",
                                                                                                  "error=\"invalid_token\""));
                                                         return response;
                                                     });

            // Act
            var run = await Tool.RunAsync(handler, ListArgs(), Tool.Token);

            // Assert
            Assert.AreEqual(1, run.ExitCode);
            StringAssert.Contains(run.Error, "error 401: unauthenticated: Bearer error=\"invalid_token\"");
            StringAssert.Contains(run.Error, "auth login");
        }

        [TestMethod]
        [TestProperty("spec", "AC-CLI-003.5")]
        [DataRow(200, 0)]
        [DataRow(500, 1)]
        public async Task ExitByOutcomeOfCall(int status, int exitCode)
        {
            // Arrange
            using var handler = RecordingHandler.Json(status, """{ "items": [] }""");

            // Act
            var run = await Tool.RunAsync(handler, ListArgs(), Tool.Token);

            // Assert
            Assert.AreEqual(exitCode, run.ExitCode, run.Error);
        }

        [TestMethod]
        [TestProperty("spec", "AC-CLI-003.5")]
        [DataRow("bogus")]
        [DataRow("tenant", "edge-gateway", "list", "--no-such-option")]
        [DataRow("tenant",
                 "dashboard",
                 "delete",
                 "--tenant",
                 "not-a-uuid",
                 "--id",
                 "x",
                 "--yes",
                 "--env",
                 "test")]
        public async Task ExitTwoOnUsageError(params string[] args)
        {
            // Arrange
            using var handler = RecordingHandler.Json(200, "{}");

            // Act
            var run = await Tool.RunAsync(handler, args);

            // Assert
            Assert.AreEqual(2, run.ExitCode, run.Error);
            StringAssert.Contains(run.Error, "error: ");
            Assert.IsEmpty(handler.Requests);
        }

        [TestMethod]
        [TestProperty("spec", "AC-CLI-003.1")]
        public async Task WriteErrorObjectForUnexpectedFailureInJsonMode()
        {
            // Arrange
            using var handler = new RecordingHandler(_ => throw new System.InvalidOperationException("the handler fell over"));

            // Act
            var run = await Tool.RunAsync(handler, ListArgs("--json"), Tool.Token);

            // Assert
            Assert.AreEqual(1, run.ExitCode);
            StringAssert.Contains(JsonNode.Parse(run.Out)!["error"]!["message"]!.GetValue<string>(), "the handler fell over");
            Assert.AreEqual("", run.Error);
        }

        [TestMethod]
        [TestProperty("spec", "AC-CLI-003.1")]
        public async Task WriteErrorObjectForMissingInputFileInJsonMode()
        {
            // Arrange
            using var handler = RecordingHandler.Json(200, "{}");

            // Act
            var run = await Tool.RunAsync(handler,
                                          Tool.OnTest("tenant",
                                                      "dashboard",
                                                      "create",
                                                      "--tenant",
                                                      Tool.Tenant,
                                                      "--input",
                                                      "no-such-body.json",
                                                      "--json"),
                                          Tool.Token);

            // Assert
            Assert.AreEqual(2, run.ExitCode);
            StringAssert.Contains(JsonNode.Parse(run.Out)!["error"]!["message"]!.GetValue<string>(), "no-such-body.json");
            Assert.AreEqual("", run.Error);
            Assert.IsEmpty(handler.Requests);
        }

        [TestMethod]
        [TestProperty("spec", "AC-CLI-003.1")]
        public async Task WriteTextBodyAsJsonStringInJsonMode()
        {
            // Arrange
            using var handler = new RecordingHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
                                                          { Content = new StringContent("plain words", new UTF8Encoding(false), "text/plain") });

            // Act
            var run = await Tool.RunAsync(handler, ListArgs("--json"), Tool.Token);

            // Assert
            Assert.AreEqual(0, run.ExitCode, run.Error);
            Assert.AreEqual("\"plain words\"", run.Out.Trim());
        }

        [TestMethod]
        [TestProperty("spec", "AC-CLI-003.3")]
        public async Task ReportNextCursorInJsonMode()
        {
            // Arrange
            using var handler = RecordingHandler.Json(200, List);

            // Act
            var run = await Tool.RunAsync(handler, ListArgs("--json"), Tool.Token);

            // Assert
            StringAssert.Contains(run.Error, "next cursor: abc");
            Assert.IsFalse(run.Out.Contains("next cursor", System.StringComparison.Ordinal), run.Out);
        }

        [TestMethod]
        [TestProperty("spec", "AC-CLI-003.7")]
        [DataRow("application/zip")]
        [DataRow("image/png")]
        public async Task WriteBinaryAnswerByteForByteToStandardOutput(string mediaType)
        {
            // Arrange
            using var handler = RecordingHandler.Bytes(200, RecordingHandler.NotUtf8, mediaType);

            // Act
            var run = await Tool.RunAsync(handler, BundleArgs(), Tool.Token);

            // Assert
            Assert.AreEqual(0, run.ExitCode, run.Error);
            CollectionAssert.AreEqual(RecordingHandler.NotUtf8, run.OutBytes);
        }

        [TestMethod]
        [TestProperty("spec", "AC-CLI-003.7")]
        [DataRow("--output", "application/zip")]
        [DataRow("-o", "image/png")]
        public async Task WriteBinaryAnswerByteForByteToStandardOutputWhenOutputIsDash(string option, string mediaType)
        {
            // Arrange
            using var handler = RecordingHandler.Bytes(200, RecordingHandler.NotUtf8, mediaType);

            // Act
            var run = await Tool.RunAsync(handler, BundleArgs(option, "-"), Tool.Token);

            // Assert
            Assert.AreEqual(0, run.ExitCode, run.Error);
            CollectionAssert.AreEqual(RecordingHandler.NotUtf8, run.OutBytes);
        }

        [TestMethod]
        [TestProperty("spec", "AC-CLI-003.10")]
        [DataRow("--output")]
        [DataRow("-o")]
        public async Task WriteBinaryAnswerByteForByteToOutputFileOnTerminal(string option)
        {
            // Arrange
            using var home = new TemporaryHome();
            var file = Path.Combine(home.Root, "bundle.zip");
            using var handler = RecordingHandler.Bytes(200, RecordingHandler.NotUtf8, "application/zip");

            // Act
            var run = await Tool.RunAsync(handler, BundleArgs(option, file), Tool.Token, outputTerminal: true);

            // Assert
            Assert.AreEqual(0, run.ExitCode, run.Error);
            CollectionAssert.AreEqual(RecordingHandler.NotUtf8, File.ReadAllBytes(file));
            Assert.IsEmpty(run.OutBytes);
        }

        [TestMethod]
        [TestProperty("spec", "AC-CLI-003.9")]
        [TestProperty("spec", "AC-CLI-003.1")]
        public async Task RefuseBinaryAnswerAsErrorObjectInJsonMode()
        {
            // Arrange
            using var handler = RecordingHandler.Bytes(200, RecordingHandler.NotUtf8, "application/zip");

            // Act
            var run = await Tool.RunAsync(handler, BundleArgs("--json"), Tool.Token);

            // Assert
            Assert.AreEqual(2, run.ExitCode, run.Error);
            var error = JsonNode.Parse(run.Out)!["error"]!;
            Assert.AreEqual("the answer is application/zip, which --json cannot carry; nothing of it was written. Run without --json, with --output <file> or standard output redirected.",
                            error["message"]!.GetValue<string>());
            Assert.AreEqual(2, error["exitCode"]!.GetValue<int>());
            Assert.AreEqual("", run.Error);
        }

        [TestMethod]
        [TestProperty("spec", "AC-CLI-003.8")]
        [DataRow("application/zip")]
        [DataRow("image/png")]
        public async Task RefuseBinaryAnswerBoundForTerminal(string mediaType)
        {
            // Arrange
            using var handler = RecordingHandler.Bytes(200, RecordingHandler.NotUtf8, mediaType);

            // Act
            var run = await Tool.RunAsync(handler, BundleArgs(), Tool.Token, outputTerminal: true);

            // Assert
            Assert.AreEqual(2, run.ExitCode, run.Error);
            Assert.IsEmpty(run.OutBytes);
            Assert.AreEqual($"error: the answer is {mediaType}, which is not text, and standard output is a terminal; nothing of it was written. " +
                            $"Pass --output <file>, or redirect standard output to a file or a pipe.{System.Environment.NewLine}",
                            run.Error);
        }

        [TestMethod]
        [TestProperty("spec", "AC-CLI-003.8")]
        [DataRow("--output")]
        [DataRow("-o")]
        public async Task RefuseBinaryAnswerBoundForTerminalWhenOutputIsDash(string option)
        {
            // Arrange
            using var handler = RecordingHandler.Bytes(200, RecordingHandler.NotUtf8, "application/zip");

            // Act
            var run = await Tool.RunAsync(handler, BundleArgs(option, "-"), Tool.Token, outputTerminal: true);

            // Assert
            Assert.AreEqual(2, run.ExitCode, run.Error);
            Assert.IsEmpty(run.OutBytes);
            StringAssert.StartsWith(run.Error, "error: the answer is application/zip, which is not text, and standard output is a terminal;");
        }

        [TestMethod]
        [TestProperty("spec", "AC-CLI-003.10")]
        [DataRow("text/csv", "\uFEFFkey,de\nsize,Größe")]
        [DataRow("application/json", """{"items":[{"id":"a","name":"Größe"}]}""")]
        public async Task WriteAnswerToOutputFileAsItArrived(string mediaType, string body)
        {
            // Arrange
            using var home = new TemporaryHome();
            var file = Path.Combine(home.Root, "answer");
            var bytes = new UTF8Encoding(false).GetBytes(body);
            using var handler = RecordingHandler.Bytes(200, bytes, mediaType);

            // Act
            var run = await Tool.RunAsync(handler, ListArgs("--output", file), Tool.Token);

            // Assert
            Assert.AreEqual(0, run.ExitCode, run.Error);
            CollectionAssert.AreEqual(bytes, File.ReadAllBytes(file));
            Assert.IsEmpty(run.OutBytes);
        }

        [TestMethod]
        [TestProperty("spec", "AC-CLI-003.10")]
        [TestProperty("spec", "AC-CLI-003.1")]
        public async Task WriteAnswerToOutputFileAndNothingToStandardOutputInJsonMode()
        {
            // Arrange
            using var home = new TemporaryHome();
            var file = Path.Combine(home.Root, "bundle.zip");
            using var handler = RecordingHandler.Bytes(200, RecordingHandler.NotUtf8, "application/zip");

            // Act
            var run = await Tool.RunAsync(handler, BundleArgs("--json", "--output", file), Tool.Token);

            // Assert
            Assert.AreEqual(0, run.ExitCode, run.Error);
            CollectionAssert.AreEqual(RecordingHandler.NotUtf8, File.ReadAllBytes(file));
            Assert.IsEmpty(run.OutBytes);
            Assert.AreEqual("", run.Error);
        }

        [TestMethod]
        [TestProperty("spec", "AC-CLI-003.11")]
        public async Task ReportErrorAndLeaveOutputFileAsItWas()
        {
            // Arrange
            using var home = new TemporaryHome();
            var file = home.Write("bundle.zip", "an earlier bundle");
            using var handler = RecordingHandler.Json(409, """{ "statusCode": "Conflict", "message": "The session is not Active." }""");

            // Act
            var run = await Tool.RunAsync(handler, BundleArgs("--output", file), Tool.Token);

            // Assert
            Assert.AreEqual(1, run.ExitCode);
            StringAssert.Contains(run.Error, "The session is not Active.");
            Assert.AreEqual("an earlier bundle", File.ReadAllText(file));
            Assert.IsEmpty(run.OutBytes);
        }

        private static string[] BundleArgs(params string[] extra)
        {
            return Tool.OnTest(["integrator", "twincat-connection", "get", "--integrator", Tool.Tenant, "--support-session-id", Tool.Id, .. extra]);
        }

        private static string[] ListArgs(params string[] extra)
        {
            return Tool.OnTest(["tenant", "edge-gateway", "list", "--tenant", Tool.Tenant, .. extra]);
        }
    }
}