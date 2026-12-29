using Bunit;
using Playtest.UI.Components;

namespace Playtest.UI.Tests.Components;

public sealed class DialogTests : BunitContext
{
    /// <summary>Its buttons can take themselves away when pressed, and Escape must still reach the window then.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_window_keeps_the_focus_once_it_is_open(bool contentTakesFocus)
    {
        JSInterop.SetupVoid("Blazor._internal.domWrapper.focus", _ => true).SetVoidResult();
        var script = JSInterop.SetupModule("./_content/Playtest.UI/Components/Dialog.razor.js");
        var keeps = script.SetupVoid("keepFocus", _ => true).SetVoidResult();

        var dialog = Render<Dialog>(p => p.Add(d => d.ContentTakesFocus, contentTakesFocus).AddChildContent("<button>Delete</button>"));
        dialog.Render();

        dialog.WaitForAssertion(() => Assert.Single(keeps.Invocations)); // not again for every change
    }
}
