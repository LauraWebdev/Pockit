using Pockit.Core.Api;
using Pockit.Core.Cores;

namespace Pockit.Core.Tests.Cores;

public sealed class AiCheckClientTests : IDisposable
{
    // Snapshot of the API
    private const string ReportJson = """
        {
          "BarabashkaD.Radio86RK":{"last_run":1797012105339,"results":{
            "DeclarationCheck":[{"name":"Author declares AI use","score":"DeclaredAi","output":["Author declares AI use: Claude"]}],
            "ContributorsCheck":[],
            "CommitsCheck":[{"name":"Co-author check","score":{"SuspectedAi":0.96153843},"output":["Of the last 26 commit messages 25 mention Claude"]}],
            "ReadmeCheck":[]},"overall_score":1.0},
          "August.Macross":{"last_run":1797012763021,"results":{
            "ReadmeCheck":[{"name":"README mentions AI usage","score":{"SuspectedAi":0.5},"output":["done with the help of ChatGPT"]}]},"overall_score":0.5},
          "dev.Few":{"last_run":1797012763021,"results":{
            "CommitsCheck":[{"name":"Co-author check","score":{"SuspectedAi":0.013},"output":["1 of 76 mention Claude"]}]},"overall_score":0.013157895},
          "jotego.jtcps1":{"last_run":1797012763021,"results":{
            "CommitsCheck":[{"name":"Pre-AI check","score":"GuaranteeHuman","output":[]},{"name":"New","score":"SomethingNew","output":[]}]},"overall_score":0.0},
          "dev.DeclaredOnly":{"last_run":1797012763021,"results":{
            "DeclarationCheck":[{"name":"Author declares AI use","score":"DeclaredAi","output":["Author declares AI use: Claude"]}]},"overall_score":1.0},
          "Obsidian.PocketTyrian":{"last_run":1793471505515,"results":{},"overall_score":0.9},
          "obsidian.PocketTyrian":{"last_run":1797012518508,"results":{},"overall_score":0.5},
          "broken.Core":null
        }
        """;

    private readonly TempDirectory _temp = new();
    private readonly AiCheckClient _client;

    public AiCheckClientTests()
    {
        var handler = new StubHttpHandler(_ => StubHttpHandler.Json(ReportJson));
        _client = new AiCheckClient(new CachedApiClient(handler.CreateClient(), new ApiCache(_temp.Path), new ManualTimeProvider(DateTimeOffset.UtcNow)));
    }

    public void Dispose() => _temp.Dispose();

    [Fact]
    public async Task GetReports_ReadsScoresAndFindings()
    {
        var reports = (await _client.GetReportsAsync()).Value;

        Assert.Equal(6, reports.Count);
        var radio = reports["barabashkad.radio86rk"];
        Assert.Equal(1.0, radio.Score);
        Assert.Equal(DateTimeOffset.FromUnixTimeMilliseconds(1797012105339), radio.CheckedAt);
        Assert.True(radio.IsDeclared);
        Assert.Equal([AiSignal.Declared, AiSignal.Suspected], radio.Findings.Select(f => f.Signal));
        Assert.Equal("CommitsCheck", radio.Findings[1].Check);
        Assert.Equal(["Of the last 26 commit messages 25 mention Claude"], radio.Findings[1].Evidence);

        // A core listed twice in different case keeps its newest run
        Assert.Equal(0.5, reports["OBSIDIAN.POCKETTYRIAN"].Score);

        // Unknown kinds of score are left out
        Assert.Equal([AiSignal.Human], reports["jotego.jtcps1"].Findings.Select(f => f.Signal));
    }

    [Fact]
    public async Task Classify_SortsCoresByScoreAndDeclaration()
    {
        var reports = (await _client.GetReportsAsync()).Value;

        // 100% is AI used, anything above 0 likely AI
        Assert.Equal(AiUse.Used, CoreAiReport.Classify(reports["BarabashkaD.Radio86RK"], []));
        Assert.Equal(AiUse.Used, CoreAiReport.Classify(reports["dev.DeclaredOnly"], []));
        Assert.Equal(AiUse.Likely, CoreAiReport.Classify(reports["August.Macross"], []));
        Assert.Equal(AiUse.Likely, CoreAiReport.Classify(reports["dev.Few"], []));
        Assert.Equal(AiUse.None, CoreAiReport.Classify(reports["jotego.jtcps1"], []));
        Assert.Equal(AiUse.Unknown, CoreAiReport.Classify(null, []));

        Assert.Equal(AiUse.Used, CoreAiReport.Classify(reports["jotego.jtcps1"], ["Claude Code"]));
        Assert.Equal(AiUse.Used, CoreAiReport.Classify(null, ["Claude Code"]));
    }
}
