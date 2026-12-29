using System.Reflection;
using System.Runtime.Versioning;
using Xunit;

namespace DSharp.Interop.Tests;

public sealed class SetupTests
{
    [Fact]
    public void RunsOnThePinnedManagedTarget()
    {
        var assembly = typeof(SetupTests).Assembly;
        Assert.Equal(".NETCoreApp,Version=v11.0", assembly.GetCustomAttribute<TargetFrameworkAttribute>()?.FrameworkName);
        Assert.DoesNotContain(assembly.GetReferencedAssemblies(),
            reference => reference.Name == "ManagedProbe");
    }
}
