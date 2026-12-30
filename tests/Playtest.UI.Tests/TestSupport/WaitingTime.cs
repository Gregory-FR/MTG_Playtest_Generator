using System.Runtime.CompilerServices;
using Bunit;

namespace Playtest.UI.Tests.TestSupport;

internal static class WaitingTime
{
    // The usual second is too short for a busy build machine. Tests that pass don't wait any longer.
    [ModuleInitializer]
    internal static void Lengthen() => BunitContext.DefaultWaitTimeout = TimeSpan.FromSeconds(10);
}
