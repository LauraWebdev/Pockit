using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Pockit.Core.Cores;

namespace Pockit.App.ViewModels;

public sealed record AiFilterOption(string Name, AiUse? Use)
{
    public static IReadOnlyList<AiFilterOption> All { get; } =
    [
        new("Any", null),
        new("No AI used", AiUse.None),
        new("Likely AI", AiUse.Likely),
        new("AI used", AiUse.Used),
    ];

    public bool Matches(AiUse use) => Use is null || Use == use;
}

/// <summary>The AI score of a core</summary>
/// <param name="Report"><see langword="null"/> when the AI check doesn't list the core</param>
/// <param name="DeclaredTools">The AI tools the core's release declares</param>
public sealed record CoreAiViewModel(CoreAiReport? Report, IReadOnlyList<string> DeclaredTools)
{
    public static CoreAiViewModel Unknown { get; } = new(null, []);

    public AiUse Use { get; } = CoreAiReport.Classify(Report, DeclaredTools);

    /// <summary>How likely AI was used in percent, <see langword="null"/> when the core wasn't checked</summary>
    public int? Percent => Use switch
    {
        AiUse.Used => 100,
        AiUse.None => 0,
        AiUse.Likely => Math.Clamp((int)Math.Round(Report!.Score * 100), 1, 99),
        _ => null,
    };

    public string PercentText => Percent is { } percent ? $"{percent}%" : "??%";

    public bool IsDeclared => DeclaredTools.Count > 0 || Report?.IsDeclared == true;

    public bool IsUsed => Use == AiUse.Used;

    public bool IsNone => Use == AiUse.None;

    public CoreTagViewModel? Tag => Use switch
    {
        AiUse.Used => new CoreTagViewModel("AI used", TagKind.Critical),
        AiUse.Likely => new CoreTagViewModel($"Likely AI ({Percent}%)", TagKind.Neutral),
        _ => null,
    };

    public string Verdict => Use switch
    {
        AiUse.Used => "AI used",
        AiUse.Likely => "Likely AI",
        AiUse.None => "No signs of AI",
        _ => "Not checked yet",
    };

    public string Explanation
    {
        get
        {
            var tools = DeclaredTools.Count > 0 ? $" The author declares {string.Join(", ", DeclaredTools)}." : IsDeclared ? " The author declares AI use." : "";
            var date = Report?.CheckedAt is { } at ? $" Checked {at.ToLocalTime().ToString("d", CultureInfo.CurrentCulture)}." : "";
            return Use switch
            {
                AiUse.Unknown => "The openFPGA AI check hasn't looked at this core.",
                _ => $"The openFPGA AI check defines how likely AI was used by looking at commits, contributors, the README and the author's declaration. {tools}{date}",
            };
        }
    }

    public IReadOnlyList<AiFindingViewModel> Findings { get; } = (Report?.Findings ?? []).Where(f => f.Signal != AiSignal.Human || f.Evidence.Count > 0).Select(f => new AiFindingViewModel(f)).ToArray();

    public bool HasFindings => Findings.Count > 0;
}

/// <summary>One check in the AI report</summary>
public sealed record AiFindingViewModel(AiFinding Finding)
{
    public string Name => Finding.Name;

    public string ScoreText => Finding.Signal switch
    {
        AiSignal.Declared => "Declared",
        AiSignal.Human => "Before AI",
        _ => $"{(int)Math.Round(Finding.Score * 100)}%",
    };

    public string Evidence => string.Join("\n", Finding.Evidence.Select(e => e.Trim()));

    public bool HasEvidence => Finding.Evidence.Count > 0;
}
