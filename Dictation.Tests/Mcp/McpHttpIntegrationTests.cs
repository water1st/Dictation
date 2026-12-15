using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using Dapper;
using Dictation.Core.Approvals;
using Dictation.Core.Configuration;
using Dictation.Core.Importing;
using Dictation.Core.Learning;
using Dictation.Core.Review;
using Dictation.Core.Statistics;
using Dictation.Core.Startup;
using Dictation.DataAccess;
using Dictation.DataAccess.Runtime;
using Dictation.Presentation;
using Dictation.Presentation.Mcp;
using Dictation.Presentation.ViewModels;
using Dictation.Tests.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace Dictation.Tests.Mcp
{
    /// <summary>真实TCP与SDK客户端验证同容器导入、来源限制及监听生命周期。</summary>
    public sealed class McpHttpIntegrationTests
    {
        private static CancellationToken Token => TestContext.Current.CancellationToken;

        [Theory]
        [InlineData("Japanese", "食べます", "jmdict:1:1", "吃")]
        [InlineData("English", "went", "go%2:01:00::", "去")]
        public async Task SdkDiscoveryAndImport_StagesWholeGroupAndRequiresUserDecision(string language, string query, string sense, string meaning)
        {
            await using var environment = await EnvironmentAsync();
            await environment.Control.ApplyAsync(new(true, environment.Port), Token);
            Assert.Equal(McpRunState.Running, environment.Status.GetStatus().State);
            await using var transport = new HttpClientTransport(new() { Endpoint = environment.Endpoint, TransportMode = HttpTransportMode.StreamableHttp });
            await using var client = await McpClient.CreateAsync(transport, cancellationToken: Token);
            var tools = await client.ListToolsAsync(cancellationToken: Token);
            Assert.Equal(new[] { "dictation_capabilities", "dictation_diagnostics", "dictation_import_prepare", "dictation_import_stage", "dictation_import_status", "dictation_learning_overview", "dictation_learning_plan_draft", "dictation_learning_plan_submit", "dictation_learning_report", "dictation_lexicon_search", "dictation_memory_details", "dictation_plan_change_status", "dictation_plans", "dictation_review_plan_draft", "dictation_review_plan_submit", "dictation_wrong_answer_history", "dictation_wrong_answers" }, tools.Select(tool => tool.Name).Order().ToArray());
            Assert.All(tools, tool => Assert.False(string.IsNullOrWhiteSpace(tool.Description)));
            Assert.False(tools.Single(tool => tool.Name == "dictation_import_stage").JsonSchema.GetProperty("properties").TryGetProperty("sourceKind", out _));
            var lookup = await CallAsync(client, "dictation_lexicon_search", new() { ["language"] = language, ["query"] = query });
            Assert.Contains(lookup.EnumerateArray(), entry => entry.GetProperty("sourceSenseId").GetString() == sense
                && entry.GetProperty("meanings").EnumerateArray().Any(item => item.GetString()!.Contains(meaning, StringComparison.Ordinal)));
            var prepared = await CallAsync(client, "dictation_import_prepare", new() { ["language"] = language, ["text"] = query + "\nunknown_zzzz" });
            Assert.Equal(2, prepared.GetProperty("lines").GetArrayLength());
            Assert.Equal(0L, await environment.ScalarAsync("SELECT COUNT(*) FROM ImportBatches;"));
            var arguments = new Dictionary<string, object?> { ["language"] = language, ["selections"] = new[] { new ImportSelectionDto(query, sense) } };
            var staged = await CallAsync(client, "dictation_import_stage", arguments);
            Assert.Equal(1, staged.GetProperty("addedCount").GetInt32());
            var batchId = staged.GetProperty("batch").GetProperty("batchId").GetString()!;
            var batch = await environment.Host.Services.GetRequiredService<IImportBatchReader>().GetBatchAsync(batchId, Token);
            Assert.Equal(ImportSourceKind.Mcp, batch.SourceKind);
            Assert.Equal(ImportBatchStatus.Pending, batch.Status);
            var group = Assert.Single(batch.Items).WordGroup!;
            Assert.Equal(language == "Japanese" ? 1 : 2, group.Members.Count);
            Assert.All(group.Members, member => Assert.NotEmpty(member.Meanings));
            Assert.Contains(group.Members.SelectMany(member => member.Forms), form => form.Surface == (language == "Japanese" ? "食べた" : "gone"));
            Assert.Equal(0L, await environment.ScalarAsync("SELECT COUNT(*) FROM WordGroups WHERE Placement IN ('Learning','Review');"));
            var repeated = await CallAsync(client, "dictation_import_stage", arguments);
            Assert.Equal(0, repeated.GetProperty("addedCount").GetInt32());
            Assert.Equal(1, repeated.GetProperty("duplicateCount").GetInt32());
            var status = await CallAsync(client, "dictation_import_status", new() { ["batchId"] = batchId });
            Assert.Equal("Pending", status.GetProperty("status").GetString());
            await environment.Host.Services.GetRequiredService<IImportInboxActions>().DecideAsync(new(batchId, batch.Items.Select(item => item.ItemId).ToArray(), ImportDecision.Discard), Token);
            status = await CallAsync(client, "dictation_import_status", new() { ["batchId"] = batchId });
            Assert.Equal("Completed", status.GetProperty("status").GetString());
            Assert.Equal(0L, await environment.ScalarAsync("SELECT COUNT(*) FROM LearningQuestionAttempts;"));
        }

        [Fact]
        public async Task PlanRequests_McpPreviewAndSubmit_OnlyDesktopConfirmationCanApply()
        {
            await using var environment = await EnvironmentAsync();
            await environment.Control.ApplyAsync(new(true, environment.Port), Token);
            await using var transport = new HttpClientTransport(new() { Endpoint = environment.Endpoint, TransportMode = HttpTransportMode.StreamableHttp });
            await using var client = await McpClient.CreateAsync(transport, cancellationToken: Token);
            var tools = await client.ListToolsAsync(cancellationToken: Token);
            var draftTool = Assert.Single(tools, tool => tool.Name == "dictation_learning_plan_draft");
            var submitTool = Assert.Single(tools, tool => tool.Name == "dictation_learning_plan_submit");
            Assert.True(draftTool.ProtocolTool.Annotations?.ReadOnlyHint);
            Assert.False(submitTool.ProtocolTool.Annotations?.ReadOnlyHint);
            Assert.DoesNotContain(tools, tool => tool.Name.Contains("_apply") || tool.Name.Contains("_reject"));
            var argument = new Dictionary<string, object?>
            {
                ["plan"] = new Dictionary<string, object?>
                {
                    ["language"] = "Japanese", ["dailyNewTarget"] = 31, ["sessionWordLimit"] = 20,
                    ["selectionMode"] = "Random", ["englishFormLabelMode"] = "GrammarName",
                    ["formCodes"] = new[] { "Dictionary" }, ["channels"] = new[] { "MeaningWriting" },
                    ["outputModes"] = new[] { "Kana" }
                }
            };
            var preview = await CallAsync(client, draftTool.Name, argument);
            Assert.Contains(preview.GetProperty("changes").EnumerateArray(), change =>
                change.GetProperty("field").GetString() == "dailyNewTarget" && change.GetProperty("newValue").GetString() == "31");
            Assert.Equal(0L, await environment.ScalarAsync("SELECT COUNT(*) FROM PendingPlanChanges;"));

            var malicious = new Dictionary<string, object?>((Dictionary<string, object?>)argument["plan"]!)
            {
                ["applyImmediately"] = true
            };
            var invalid = await client.CallToolAsync(submitTool.Name, new Dictionary<string, object?> { ["plan"] = malicious }, cancellationToken: Token);
            Assert.True(invalid.IsError);
            Assert.Equal(0L, await environment.ScalarAsync("SELECT COUNT(*) FROM PendingPlanChanges;"));

            var request = await CallAsync(client, submitTool.Name, argument);
            var id = request.GetProperty("requestId").GetGuid();
            var statusQuery = new Dictionary<string, object?> { ["requestId"] = id.ToString("D") };
            Assert.Equal("Pending", (await CallAsync(client, "dictation_plan_change_status", statusQuery)).GetProperty("status").GetString());
            Assert.Equal(0L, await environment.ScalarAsync("SELECT COUNT(*) FROM LearningPlans;"));
            Assert.Equal(0L, await environment.ScalarAsync("SELECT COUNT(*) FROM ReviewFormMemories;"));

            using var scope = environment.Host.Services.CreateScope();
            var approvals = scope.ServiceProvider.GetRequiredService<PendingPlanChangesViewModel>();
            await approvals.RefreshAsync(Token);
            approvals.SelectedRequest = Assert.Single(approvals.Requests);
            Assert.Equal(id, approvals.SelectedRequest.RequestId);
            Assert.Equal(PlanChangeStatus.Pending, approvals.SelectedRequest.Status);
            approvals.BeginApply();
            approvals.CancelConfirmation();
            await approvals.ConfirmAsync(Token);
            Assert.Equal(0L, await environment.ScalarAsync("SELECT COUNT(*) FROM LearningPlans;"));

            approvals.BeginApply();
            await approvals.ConfirmAsync(Token);
            Assert.Equal("Applied", (await CallAsync(client, "dictation_plan_change_status", statusQuery)).GetProperty("status").GetString());
            Assert.Equal(31L, await environment.ScalarAsync("SELECT DailyNewTarget FROM LearningPlans WHERE Language='Japanese';"));
            Assert.Equal(0L, await environment.ScalarAsync("SELECT COUNT(*) FROM ReviewFormMemories;"));
        }

        [Theory]
        [InlineData("evil.test", null)]
        [InlineData("localhost", null)]
        [InlineData("127.0.0.1:1", null)]
        [InlineData(null, "https://evil.test")]
        [InlineData(null, "null")]
        [InlineData(null, "http://localhost")]
        [InlineData(null, "http://127.0.0.1:1")]
        [InlineData(null, "")]
        public async Task WrongHostOrOrigin_IsRejectedBeforeAnyToolWrite(string? host, string? origin)
        {
            await using var environment = await EnvironmentAsync();
            await environment.Control.ApplyAsync(new(true, environment.Port), Token);
            using var client = new HttpClient();
            using var request = new HttpRequestMessage(HttpMethod.Post, environment.Endpoint)
            {
                Content = new StringContent("{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"tools/call\",\"params\":{\"name\":\"dictation_import_stage\",\"arguments\":{\"language\":\"Japanese\",\"selections\":[{\"sourceText\":\"食べる\",\"sourceSenseId\":\"jmdict:1:1\"}]}}}", Encoding.UTF8, "application/json")
            };
            request.Headers.Accept.ParseAdd("application/json"); request.Headers.Accept.ParseAdd("text/event-stream");
            request.Headers.Add("MCP-Protocol-Version", "2025-11-25");
            if (host is not null) request.Headers.Host = host;
            if (origin is not null) request.Headers.TryAddWithoutValidation("Origin", origin);
            using var response = await client.SendAsync(request, Token);
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
            Assert.False(response.Headers.Contains("Access-Control-Allow-Origin"));
            Assert.Equal(0L, await environment.ScalarAsync("SELECT COUNT(*) FROM ImportBatches;"));
        }

        [Fact]
        public async Task DisabledConflictRetryAndShutdown_DoNotLeakPortOrAbortHost()
        {
            await using var environment = await EnvironmentAsync();
            Assert.Equal(McpRunState.Disabled, environment.Status.GetStatus().State);
            using var owner = new TcpListener(IPAddress.Loopback, environment.Port);
            owner.Start();
            await environment.Control.ApplyAsync(new(true, environment.Port), Token);
            Assert.Equal(McpRunState.Failed, environment.Status.GetStatus().State);
            Assert.NotNull(environment.Status.GetStatus().ErrorMessage);
            Assert.DoesNotContain(environment.Directory.Path, environment.Status.GetStatus().ErrorMessage!, StringComparison.OrdinalIgnoreCase);
            owner.Stop();
            await environment.Control.ApplyAsync(new(true, environment.Port), Token);
            await environment.Control.ApplyAsync(new(true, environment.Port), Token);
            Assert.Equal(McpRunState.Running, environment.Status.GetStatus().State);
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => environment.Control.ApplyAsync(new(false, environment.Port), new CancellationToken(true)));
            Assert.Equal(McpRunState.Running, environment.Status.GetStatus().State);
            await environment.Control.ApplyAsync(new(false, environment.Port), Token);
            owner.Start(); owner.Stop();
            await environment.Control.ApplyAsync(new(true, environment.Port), Token);
            await environment.Host.StopAsync(Token);
            owner.Start(); owner.Stop();
        }

        [Fact]
        public async Task SameOriginAndInvalidParameters_UseSdkErrorsWithoutWritingUserProgress()
        {
            await using var environment = await EnvironmentAsync();
            await environment.Control.ApplyAsync(new(true, environment.Port), Token);
            await using var transport = new HttpClientTransport(new() { Endpoint = environment.Endpoint, AdditionalHeaders = new Dictionary<string, string> { ["Origin"] = $"http://127.0.0.1:{environment.Port}" } });
            await using var client = await McpClient.CreateAsync(transport, cancellationToken: Token);
            foreach (var arguments in new Dictionary<string, object?>[]
            {
                new() { ["language"] = "Japanese", ["selections"] = Array.Empty<ImportSelectionDto>() },
                new() { ["language"] = "Japanese", ["selections"] = new[] { new ImportSelectionDto("went", "go%2:01:00::") } },
                new() { ["language"] = "English", ["selections"] = Enumerable.Repeat(new ImportSelectionDto("went", "go%2:01:00::"), 101).ToArray() }
            })
            {
                var error = await client.CallToolAsync("dictation_import_stage", arguments, cancellationToken: Token);
                Assert.True(error.IsError);
                Assert.DoesNotContain(environment.Directory.Path, string.Join("", error.Content.OfType<TextContentBlock>().Select(item => item.Text)), StringComparison.OrdinalIgnoreCase);
            }
            Assert.True((await client.CallToolAsync("dictation_import_status", new Dictionary<string, object?> { ["batchId"] = "unknown" }, cancellationToken: Token)).IsError);
            await Assert.ThrowsAnyAsync<Exception>(() => client.CallToolAsync("dictation_confirm", new Dictionary<string, object?>(), cancellationToken: Token).AsTask());
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => client.CallToolAsync("dictation_import_stage", new Dictionary<string, object?>(), cancellationToken: new CancellationToken(true)).AsTask());
            Assert.Equal(0L, await environment.ScalarAsync("SELECT COUNT(*) FROM ImportBatches;"));
        }

        [Theory]
        [InlineData(LearningLanguage.Japanese, "食べる", "jmdict:1:1", "Dictionary", LearningOutputMode.Kana)]
        [InlineData(LearningLanguage.English, "go", "go%2:01:00::", "Base", LearningOutputMode.Latin)]
        public async Task LearningQueries_RealHistoryAndMemories_MatchCoreWithoutWriting(
            LearningLanguage language, string word, string sense, string formCode, LearningOutputMode outputMode)
        {
            await using var environment = await EnvironmentAsync();
            var services = environment.Host.Services;
            var stage = await services.GetRequiredService<IImportStaging>().StageAsync(new(language,
                ImportSourceKind.Manual, new[] { new ImportSelectionDto(word, sense) }), Token);
            var item = Assert.Single(stage.Batch.Items);
            await services.GetRequiredService<IImportInboxActions>().DecideAsync(new(stage.Batch.BatchId,
                new[] { item.ItemId }, ImportDecision.Learning), Token);
            await services.GetRequiredService<ILearningPlanEditor>().SaveAsync(new(language, 20, 20,
                LearningSelectionMode.Sequential, EnglishFormLabelMode.GrammarName, null, new[] { formCode },
                new[] { LearningChannel.Dictation }, new[] { outputMode }), Token);
            var sessions = services.GetRequiredService<LearningSessionService>();
            var session = await sessions.StartOrResumeAsync(new(language), Token);
            var question = (await sessions.GetCurrentQuestionAsync(session.SessionId, Token))!;
            // 英语词组包含关联成员；先定位锚定义项，避免随机出题使错误落在另一成员上。
            while (language == LearningLanguage.English && question.SpokenText != word)
            {
                question = (await sessions.SubmitAnswerAsync(new(session.SessionId, question.QuestionId, question.SpokenText), Token)).NextQuestion!;
                Assert.NotNull(question);
            }
            var feedback = await sessions.SubmitAnswerAsync(new(session.SessionId, question.QuestionId, "故意写错"), Token);
            for (var index = 0; feedback.NextQuestion is { } next && index < 100; index++)
            {
                feedback = await sessions.SubmitAnswerAsync(new(session.SessionId, next.QuestionId, next.SpokenText), Token);
            }
            Assert.Null(feedback.NextQuestion);
            var expectedLibrary = await services.GetRequiredService<IReviewLibraryQuery>().LoadAsync(language, Token);
            var expectedMemory = Assert.Single(expectedLibrary.Groups.Single().Forms,
                form => form.SourceSenseId == sense && form.FormCode == formCode);
            Assert.True(expectedMemory.HasMemory);
            var before = await UserDataAsync(environment);
            await environment.Control.ApplyAsync(new(true, environment.Port), Token);
            await using var transport = new HttpClientTransport(new() { Endpoint = environment.Endpoint });
            await using var client = await McpClient.CreateAsync(transport, cancellationToken: Token);
            var tools = await client.ListToolsAsync(cancellationToken: Token);
            var newNames = new[] { "dictation_learning_overview", "dictation_wrong_answers", "dictation_wrong_answer_history", "dictation_memory_details", "dictation_plans" };
            foreach (var name in newNames)
            {
                var tool = tools.Single(tool => tool.Name == name);
                Assert.True(tool.ProtocolTool.Annotations!.ReadOnlyHint);
                Assert.False(tool.ProtocolTool.Annotations.DestructiveHint);
                Assert.False(tool.ProtocolTool.Annotations.OpenWorldHint);
                Assert.Contains("language", tool.JsonSchema.GetProperty("required").EnumerateArray().Select(value => value.GetString()));
            }
            var arguments = new Dictionary<string, object?> { ["language"] = language.ToString() };
            var overview = await CallAsync(client, "dictation_learning_overview", arguments);
            Assert.Equal(1, overview.GetProperty("statistics").GetProperty("learnedGroupCount").GetInt32());
            var expectedStatistics = await services.GetRequiredService<ILanguageStatisticsReader>().LoadAsync(language, Token);
            Assert.Equal(expectedStatistics.TodayLearnedGroupCount, overview.GetProperty("statistics").GetProperty("todayLearnedGroupCount").GetInt64());
            var errors = await CallAsync(client, "dictation_wrong_answers", arguments);
            Assert.Equal(1, errors.GetProperty("totalCount").GetInt32());
            Assert.Equal(1, errors.GetProperty("items")[0].GetProperty("errorCount").GetInt32());
            arguments["wordGroupId"] = item.WordGroupId;
            arguments["sourceSenseId"] = sense;
            arguments["formCode"] = formCode;
            var memories = await CallAsync(client, "dictation_memory_details", arguments);
            var memory = memories.GetProperty("items")[0].GetProperty("memory");
            Assert.Equal(expectedMemory.Stability, memory.GetProperty("stability").GetDouble());
            Assert.Equal(expectedMemory.Difficulty, memory.GetProperty("difficulty").GetDouble());
            Assert.Equal(expectedMemory.DueAtUtc, memory.GetProperty("dueAtUtc").GetDateTimeOffset());
            Assert.Equal(expectedMemory.ReviewCount, memory.GetProperty("reviewCount").GetInt32());
            var history = await CallAsync(client, "dictation_wrong_answer_history", arguments);
            Assert.Equal("故意写错", history.GetProperty("items")[0].GetProperty("submittedText").GetString());
            arguments["language"] = language == LearningLanguage.Japanese ? "English" : "Japanese";
            Assert.Equal(0, (await CallAsync(client, "dictation_memory_details", arguments)).GetProperty("totalCount").GetInt32());
            Assert.Equal(0, (await CallAsync(client, "dictation_wrong_answer_history", arguments)).GetProperty("totalCount").GetInt32());
            var plans = await CallAsync(client, "dictation_plans", new() { ["language"] = language.ToString() });
            Assert.Equal(formCode, plans.GetProperty("learning").GetProperty("formCodes")[0].GetString());
            var concurrent = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => CallAsync(client,
                "dictation_learning_overview", new() { ["language"] = language.ToString() })));
            Assert.All(concurrent, result => Assert.Equal(1, result.GetProperty("statistics").GetProperty("learnedGroupCount").GetInt32()));
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => client.CallToolAsync("dictation_memory_details",
                new Dictionary<string, object?> { ["language"] = language.ToString() }, cancellationToken: new(true)).AsTask());
            foreach (var invalid in new Dictionary<string, object?>[]
            {
                new() { ["language"] = language.ToString(), ["limit"] = 101 },
                new() { ["language"] = language.ToString(), ["offset"] = -1 },
                new() { ["language"] = "Chinese" },
                new()
            })
            {
                var error = await client.CallToolAsync("dictation_memory_details", invalid, cancellationToken: Token);
                Assert.True(error.IsError);
                Assert.DoesNotContain(environment.Directory.Path, string.Join("", error.Content.OfType<TextContentBlock>().Select(block => block.Text)));
            }
            Assert.Equal(before, await UserDataAsync(environment));
        }

        private static async Task<string> UserDataAsync(McpEnvironment environment)
        {
            await using var connection = environment.Host.Services.GetRequiredService<SqliteConnectionFactory>().CreateConnection();
            await connection.OpenAsync(Token);
            var names = await connection.QueryAsync<string>("SELECT name FROM sqlite_master WHERE type='table' AND name NOT LIKE 'sqlite_%' ORDER BY name;");
            var values = new List<string>();
            foreach (var name in names)
            {
                values.Add(name + JsonSerializer.Serialize(await connection.QueryAsync("SELECT * FROM \"" + name.Replace("\"", "\"\"") + "\" ORDER BY rowid;")));
            }
            return string.Join("\n", values);
        }

        [Theory]
        [InlineData(LearningLanguage.English)]
        [InlineData(LearningLanguage.Japanese)]
        public async Task LearningReport_FixedSnapshot_MatchesUiExportWithNoDatabaseWrites(LearningLanguage language)
        {
            var clock = new StatisticsTestClock();
            await using var environment = await EnvironmentAsync(clock: clock);
            var services = environment.Host.Services;
            await environment.Control.ApplyAsync(new(true, environment.Port), Token);
            await using var transport = new HttpClientTransport(new() { Endpoint = environment.Endpoint });
            await using var client = await McpClient.CreateAsync(transport, cancellationToken: Token);
            var tool = Assert.Single(await client.ListToolsAsync(cancellationToken: Token),
                candidate => candidate.Name == "dictation_learning_report");
            Assert.True(tool.ProtocolTool.Annotations!.ReadOnlyHint);
            Assert.False(tool.ProtocolTool.Annotations.DestructiveHint);
            Assert.False(tool.ProtocolTool.Annotations.OpenWorldHint);
            Assert.DoesNotContain("path", tool.JsonSchema.GetProperty("properties").EnumerateObject().Select(field => field.Name));

            using var viewModel = new StatisticsViewModel(services.GetRequiredService<ICheckInCalendarReader>(), clock,
                services.GetRequiredService<ILanguageStatisticsReader>());
            viewModel.Initialize(language);
            var before = await UserDataAsync(environment);
            var jsonPath = Path.Combine(environment.Directory.Path, "学习报告.json");
            var markdownPath = Path.Combine(environment.Directory.Path, "学习报告.md");
            await viewModel.ExportReportAsync(jsonPath, LearningReportFormat.Json, Token);
            await viewModel.ExportReportAsync(markdownPath, LearningReportFormat.Markdown, Token);

            var arguments = new Dictionary<string, object?> { ["language"] = language.ToString() };
            var jsonResult = await client.CallToolAsync(tool.Name, arguments, cancellationToken: Token);
            Assert.NotEqual(true, jsonResult.IsError);
            var fileJson = await File.ReadAllTextAsync(jsonPath, Token);
            Assert.Equal(fileJson, Assert.Single(jsonResult.Content.OfType<TextContentBlock>()).Text);
            var report = Assert.IsType<JsonElement>(jsonResult.StructuredContent);
            Assert.Equal(1, report.GetProperty("schemaVersion").GetInt32());
            Assert.Equal(language.ToString(), report.GetProperty("language").GetString());
            Assert.Equal(0, report.GetProperty("learnedGroupCount").GetInt32());
            Assert.Equal(0, report.GetProperty("retentionTrend").GetArrayLength());

            arguments["format"] = "markdown";
            var markdown = await client.CallToolAsync(tool.Name, arguments, cancellationToken: Token);
            Assert.NotEqual(true, markdown.IsError);
            Assert.Equal(await File.ReadAllTextAsync(markdownPath, Token), Assert.Single(markdown.Content.OfType<TextContentBlock>()).Text);

            arguments["format"] = "pdf";
            var invalid = await client.CallToolAsync(tool.Name, arguments, cancellationToken: Token);
            Assert.True(invalid.IsError);
            Assert.DoesNotContain(environment.Directory.Path, Assert.Single(invalid.Content.OfType<TextContentBlock>()).Text);
            Assert.Equal(before, await UserDataAsync(environment));
        }

        [Fact]
        public async Task InputSchemas_Discovery_UsesSingleTypeStringsAndPortableNames()
        {
            await using var environment = await EnvironmentAsync();
            await environment.Control.ApplyAsync(new(true, environment.Port), Token);
            await using var transport = new HttpClientTransport(new() { Endpoint = environment.Endpoint });
            await using var client = await McpClient.CreateAsync(transport, cancellationToken: Token);
            var tools = await client.ListToolsAsync(cancellationToken: Token);
            foreach (var tool in tools)
            {
                Assert.Matches("^[A-Za-z][A-Za-z0-9_]*$", tool.Name);
                AssertPortableSchema(tool.JsonSchema);
            }
            foreach (var name in new[] { "dictation_wrong_answers", "dictation_memory_details" })
            {
                var schema = tools.Single(tool => tool.Name == name).JsonSchema;
                var required = schema.GetProperty("required").EnumerateArray().Select(item => item.GetString()).ToArray();
                Assert.Contains("language", required);
                foreach (var field in new[] { "wordGroupId", "sourceSenseId", "formCode" })
                {
                    Assert.DoesNotContain(field, required);
                    Assert.Equal(new[] { "string", "null" }, schema.GetProperty("properties").GetProperty(field)
                        .GetProperty("anyOf").EnumerateArray().Select(branch => branch.GetProperty("type").GetString()));
                }
                Assert.Equal(20, schema.GetProperty("properties").GetProperty("limit").GetProperty("default").GetInt32());
                Assert.Equal(0, schema.GetProperty("properties").GetProperty("offset").GetProperty("default").GetInt32());
            }
            var selection = tools.Single(tool => tool.Name == "dictation_import_stage").JsonSchema
                .GetProperty("properties").GetProperty("selections").GetProperty("items");
            var meaning = selection.GetProperty("properties").GetProperty("chineseMeaningOverride");
            Assert.Equal(new[] { "array", "null" }, meaning.GetProperty("anyOf").EnumerateArray().Select(branch => branch.GetProperty("type").GetString()));
            Assert.Equal("string", meaning.GetProperty("items").GetProperty("type").GetString());
            Assert.DoesNotContain("chineseMeaningOverride", selection.GetProperty("required").EnumerateArray().Select(item => item.GetString()));
        }

        [Theory]
        [InlineData("dictation_memory_details", 4)]
        [InlineData("dictation_wrong_answers", 0)]
        public async Task InputSchemas_NullableFilters_PreserveOmittedNullAndActualValues(string tool, int total)
        {
            await using var environment = await EnvironmentAsync();
            var services = environment.Host.Services;
            var staged = await services.GetRequiredService<IImportStaging>().StageAsync(new(LearningLanguage.Japanese,
                ImportSourceKind.Manual, new[] { new ImportSelectionDto("食べる", "jmdict:1:1") }), Token);
            var item = Assert.Single(staged.Batch.Items);
            await services.GetRequiredService<IImportInboxActions>().DecideAsync(new(staged.Batch.BatchId,
                new[] { item.ItemId }, ImportDecision.Review), Token);
            var before = await UserDataAsync(environment);
            await environment.Control.ApplyAsync(new(true, environment.Port), Token);
            await using var transport = new HttpClientTransport(new() { Endpoint = environment.Endpoint });
            await using var client = await McpClient.CreateAsync(transport, cancellationToken: Token);
            var omitted = await CallAsync(client, tool, new() { ["language"] = "Japanese" });
            var explicitNull = await CallAsync(client, tool, new() { ["language"] = "Japanese", ["wordGroupId"] = null, ["sourceSenseId"] = null, ["formCode"] = null });
            Assert.Equal(total, omitted.GetProperty("totalCount").GetInt32());
            Assert.Equal(total, explicitNull.GetProperty("totalCount").GetInt32());
            var selected = await CallAsync(client, tool, new() { ["language"] = "Japanese", ["wordGroupId"] = item.WordGroupId, ["sourceSenseId"] = "jmdict:1:1", ["formCode"] = "Dictionary" });
            Assert.Equal(tool == "dictation_memory_details" ? 1 : 0, selected.GetProperty("totalCount").GetInt32());
            Assert.Equal(before, await UserDataAsync(environment));
        }

        [Theory]
        [InlineData("omitted", "吃")]
        [InlineData("null", "吃")]
        [InlineData("array", "自定义释义")]
        public async Task InputSchemas_NullableMeaningOverride_PreservesImportSemantics(string mode, string expected)
        {
            await using var environment = await EnvironmentAsync();
            await environment.Control.ApplyAsync(new(true, environment.Port), Token);
            await using var transport = new HttpClientTransport(new() { Endpoint = environment.Endpoint });
            await using var client = await McpClient.CreateAsync(transport, cancellationToken: Token);
            var selection = new Dictionary<string, object?> { ["sourceText"] = "食べる", ["sourceSenseId"] = "jmdict:1:1" };
            if (mode != "omitted")
            {
                selection["chineseMeaningOverride"] = mode == "null" ? null : new[] { "自定义释义" };
            }
            var result = await CallAsync(client, "dictation_import_stage", new() { ["language"] = "Japanese", ["selections"] = new[] { selection } });
            Assert.Equal("Pending", result.GetProperty("batch").GetProperty("status").GetString());
            var meanings = result.GetProperty("batch").GetProperty("items")[0].GetProperty("wordGroup")
                .GetProperty("members")[0].GetProperty("meanings").EnumerateArray().Select(value => value.GetString());
            Assert.Contains(expected, meanings);
            Assert.Equal(0L, await environment.ScalarAsync("SELECT COUNT(*) FROM WordGroups WHERE Placement IN ('Learning','Review');"));
        }

        [Fact]
        public async Task InputSchemas_ScalarMeaningOverride_ReturnsErrorWithoutStaging()
        {
            await using var environment = await EnvironmentAsync();
            await environment.Control.ApplyAsync(new(true, environment.Port), Token);
            await using var transport = new HttpClientTransport(new() { Endpoint = environment.Endpoint });
            await using var client = await McpClient.CreateAsync(transport, cancellationToken: Token);
            var result = await client.CallToolAsync("dictation_import_stage", new Dictionary<string, object?>
            {
                ["language"] = "Japanese",
                ["selections"] = new[] { new Dictionary<string, object?> { ["sourceText"] = "食べる", ["sourceSenseId"] = "jmdict:1:1", ["chineseMeaningOverride"] = "自定义释义" } }
            }, cancellationToken: Token);
            Assert.True(result.IsError);
            Assert.Equal(0L, await environment.ScalarAsync("SELECT COUNT(*) FROM ImportBatches;"));
        }

        private static void AssertPortableSchema(JsonElement schema)
        {
            if (schema.ValueKind == JsonValueKind.Object)
            {
                if (schema.TryGetProperty("type", out var type))
                {
                    Assert.Equal(JsonValueKind.String, type.ValueKind);
                    Assert.Contains(type.GetString(), new[] { "object", "array", "string", "number", "integer", "boolean", "null" });
                }
                foreach (var property in schema.EnumerateObject())
                {
                    if (property.Name is "default" or "enum" or "const" or "examples")
                    {
                        continue;
                    }
                    if (property.Name == "properties")
                    {
                        foreach (var field in property.Value.EnumerateObject())
                        {
                            Assert.Matches("^[A-Za-z][A-Za-z0-9_]*$", field.Name);
                        }
                    }
                    AssertPortableSchema(property.Value);
                }
            }
            else if (schema.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in schema.EnumerateArray())
                {
                    AssertPortableSchema(item);
                }
            }
        }

        private static async Task<JsonElement> CallAsync(McpClient client, string name, Dictionary<string, object?> arguments)
        {
            var result = await client.CallToolAsync(name, arguments, cancellationToken: Token);
            Assert.NotEqual(true, result.IsError);
            using var document = JsonDocument.Parse(Assert.Single(result.Content.OfType<TextContentBlock>()).Text);
            return document.RootElement.Clone();
        }

        [Fact]
        public async Task MultipleOriginsAndCrossSitePreflight_DoNotReachTools()
        {
            await using var environment = await EnvironmentAsync();
            await environment.Control.ApplyAsync(new(true, environment.Port), Token);
            using var client = new HttpClient();
            using var multiple = new HttpRequestMessage(HttpMethod.Post, environment.Endpoint) { Content = new StringContent("{}", Encoding.UTF8, "application/json") };
            multiple.Headers.TryAddWithoutValidation("Origin", new[] { $"http://127.0.0.1:{environment.Port}", "https://evil.test" });
            using var response = await client.SendAsync(multiple, Token);
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
            using var preflight = new HttpRequestMessage(HttpMethod.Options, environment.Endpoint);
            preflight.Headers.Add("Origin", "https://evil.test");
            preflight.Headers.Add("Access-Control-Request-Method", "POST");
            using var denied = await client.SendAsync(preflight, Token);
            Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
            Assert.False(denied.Headers.Contains("Access-Control-Allow-Origin"));
            Assert.Equal(0L, await environment.ScalarAsync("SELECT COUNT(*) FROM ImportBatches;"));
        }

        [Fact]
        public async Task OversizedRequest_IsRejectedBeforeStaging()
        {
            await using var environment = await EnvironmentAsync();
            await environment.Control.ApplyAsync(new(true, environment.Port), Token);
            using var client = new HttpClient();
            using var request = new HttpRequestMessage(HttpMethod.Post, environment.Endpoint)
            {
                Content = new StringContent("{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"tools/call\",\"params\":{\"name\":\"dictation_import_stage\",\"arguments\":{\"language\":\"Japanese\",\"selections\":[{\"sourceText\":\"食べる\",\"sourceSenseId\":\"jmdict:1:1\"}],\"padding\":\"" + new string('x', 1024 * 1024) + "\"}}}", Encoding.UTF8, "application/json")
            };
            request.Headers.Accept.ParseAdd("application/json");
            request.Headers.Accept.ParseAdd("text/event-stream");
            request.Headers.Add("MCP-Protocol-Version", "2025-11-25");
            using var response = await client.SendAsync(request, Token);
            Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
            Assert.Equal(0L, await environment.ScalarAsync("SELECT COUNT(*) FROM ImportBatches;"));
        }

        [Fact]
        public async Task EnabledStartup_BindsAfterDatabaseInitializationAndSupportsPortChange()
        {
            await using var environment = await EnvironmentAsync(port => $"{{\"Mcp\":{{\"Enabled\":true,\"Port\":{port}}}}}");
            Assert.Equal(McpRunState.Running, environment.Status.GetStatus().State);
            await using var transport = new HttpClientTransport(new() { Endpoint = environment.Endpoint });
            await using var client = await McpClient.CreateAsync(transport, cancellationToken: Token);
            Assert.NotEmpty(await client.ListToolsAsync(cancellationToken: Token));
            using var next = new TcpListener(IPAddress.Loopback, 0);
            next.Start();
            var nextPort = ((IPEndPoint)next.LocalEndpoint).Port;
            next.Stop();
            await environment.Control.ApplyAsync(new(true, nextPort), Token);
            Assert.Equal(nextPort, environment.Status.GetStatus().Endpoint.Port);
            using var previous = new TcpListener(IPAddress.Loopback, environment.Port);
            previous.Start();
            previous.Stop();
            await using var nextTransport = new HttpClientTransport(new() { Endpoint = environment.Status.GetStatus().Endpoint });
            await using var nextClient = await McpClient.CreateAsync(nextTransport, cancellationToken: Token);
            Assert.NotEmpty(await nextClient.ListToolsAsync(cancellationToken: Token));
        }

        [Theory]
        [InlineData("{")]
        [InlineData("{\"Mcp\":{\"Enabled\":\"invalid\"}}")]
        [InlineData("{\"Mcp\":{\"Port\":1}}")]
        public async Task BrokenConfiguration_DoesNotAbortHostAndCanBeRepaired(string json)
        {
            await using var environment = await EnvironmentAsync(_ => json);
            Assert.Equal(McpRunState.Failed, environment.Status.GetStatus().State);
            Assert.DoesNotContain(environment.Directory.Path, environment.Status.GetStatus().ErrorMessage!, StringComparison.OrdinalIgnoreCase);
            var settings = environment.Host.Services.GetRequiredService<McpSettingsService>();
            await settings.SaveAsync(new(true, environment.Port), Token);
            await environment.Control.ApplyAsync(settings.Load(), Token);
            Assert.Equal(McpRunState.Running, environment.Status.GetStatus().State);
        }

        [Fact]
        public async Task IncompleteRequest_ShutdownReleasesPortWithoutWritingBatch()
        {
            await using var environment = await EnvironmentAsync();
            await environment.Control.ApplyAsync(new(true, environment.Port), Token);
            using var client = new TcpClient();
            await client.ConnectAsync(IPAddress.Loopback, environment.Port, Token);
            var bytes = Encoding.ASCII.GetBytes($"POST /mcp HTTP/1.1\r\nHost: 127.0.0.1:{environment.Port}\r\nContent-Type: application/json\r\nAccept: application/json, text/event-stream\r\nMCP-Protocol-Version: 2025-11-25\r\nContent-Length: 1000\r\n\r\n{{");
            await client.GetStream().WriteAsync(bytes, Token);
            await environment.Host.StopAsync(Token).WaitAsync(TimeSpan.FromSeconds(12), Token);
            using var owner = new TcpListener(IPAddress.Loopback, environment.Port);
            owner.Start();
            Assert.Equal(0L, await environment.ScalarAsync("SELECT COUNT(*) FROM ImportBatches;"));
        }

        private static async Task<McpEnvironment> EnvironmentAsync(Func<int, string>? configuration = null, TimeProvider? clock = null)
        {
            var directory = new TemporaryDirectory();
            var paths = new ApplicationPaths(directory.Path);
            LexiconTestDatabases.CreateBoth(paths);
            using var reservation = new TcpListener(IPAddress.Loopback, 0);
            reservation.Start();
            var port = ((IPEndPoint)reservation.LocalEndpoint).Port;
            reservation.Stop();
            if (configuration is not null)
            {
                Directory.CreateDirectory(paths.Config);
                await File.WriteAllTextAsync(Path.Combine(paths.Config, "mcp.json"), configuration(port), Token);
            }
            var host = Host.CreateDefaultBuilder().ConfigureAppConfiguration(builder => builder.SetBasePath(directory.Path)
                .AddDictationMcpConfiguration()).ConfigureServices(services =>
                {
                    services.AddDictationDataAccess(directory.Path).AddDictationCore().AddDictationMcp().AddDictationPresentation();
                    if (clock is not null) services.AddSingleton(clock);
                }).Build();
            await host.Services.GetRequiredService<StartupInitializer>().InitializeAsync(Token);
            await host.StartAsync(Token);
            return new(host, directory, port);
        }

        /// <summary>持有测试专属Host和临时数据库，不接触本机正式资源或配置。</summary>
        private sealed class McpEnvironment(IHost host, TemporaryDirectory directory, int port) : IAsyncDisposable
        {
            internal IHost Host => host;
            internal TemporaryDirectory Directory => directory;
            internal int Port => port;
            internal Uri Endpoint => new($"http://127.0.0.1:{port}/mcp");
            internal IMcpHostControl Control => host.Services.GetRequiredService<IMcpHostControl>();
            internal IMcpStatusReader Status => host.Services.GetRequiredService<IMcpStatusReader>();
            internal async Task<long> ScalarAsync(string sql)
            {
                await using var connection = host.Services.GetRequiredService<SqliteConnectionFactory>().CreateConnection();
                await connection.OpenAsync(Token);
                return await connection.ExecuteScalarAsync<long>(sql);
            }
            public async ValueTask DisposeAsync()
            {
                await host.StopAsync(CancellationToken.None);
                if (host is IAsyncDisposable disposable) await disposable.DisposeAsync(); else host.Dispose();
                directory.Dispose();
            }
        }
    }
}
