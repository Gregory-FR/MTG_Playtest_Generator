using AngleSharp.Dom;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Playtest.Core.Cards;
using Playtest.Core.Creator;
using Playtest.Core.Images;
using Playtest.Core.Projects;
using Playtest.Core.Settings;
using Playtest.UI.State;

namespace Playtest.UI.Tests.TestSupport;

/// <summary>The app's screens over invented services. A test adds the art finders it needs.</summary>
public abstract class AppTests : BunitContext
{
    private protected FakeProjects Projects { get; } = new();
    private protected FakeSettings Settings { get; } = new();
    private protected FakeRenderer CardRenderer { get; } = new();
    private protected FakeImages Images { get; } = new();
    private protected FakeCardDatabase Database { get; } = new();
    private protected FakeMadeCards Made { get; } = new();
    private protected FakeSymbols Symbols { get; } = new();
    private protected FakeRemaker Remaker { get; } = new();
    private protected FakeCreatorRenderer CreatorRenderer { get; } = new();

    protected AppTests()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        foreach (var script in new[] { "Pages/Home", "Features/Art/ArtChooser", "Features/Art/ArtGallery", "Features/Creator/CardEditor" })
            JSInterop.SetupModule($"./_content/Playtest.UI/{script}.razor.js").Mode = JSRuntimeMode.Loose;
        Services.AddSingleton<IProjectStore>(Projects);
        Services.AddSingleton<ISettingsStore>(Settings);
        Services.AddSingleton<ICardRenderer>(CardRenderer);
        Services.AddSingleton<IImageLibrary>(Images);
        Services.AddSingleton<ICardDatabase>(Database);
        Services.AddSingleton<ICardNames>(new FakeNames());
        Services.AddSingleton<ICustomCardStore>(Made);
        Services.AddSingleton<ICustomCardRenderer>(CreatorRenderer);
        Services.AddSingleton<ISetSymbols>(Symbols);
        Services.AddSingleton<ICardRemaker>(Remaker);
        Services.AddPlaytestUi();
    }

    protected Workspace Workspace => Services.GetRequiredService<Workspace>();

    /// <summary>The key of each card's art.</summary>
    protected string?[] Keys => [.. Workspace.Project.Cards.Select(c => c.Art?.Key)];

    protected static IElement Button<T>(IRenderedComponent<T> screen, string text) where T : IComponent =>
        screen.FindAll("button").Last(b => b.TextContent.Trim() == text);
}
