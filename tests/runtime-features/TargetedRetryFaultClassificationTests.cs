using DSharp.Runtime;
using Xunit;

namespace DSharp.Runtime.Tests.Features;

public sealed class TargetedRetryFaultClassificationTests
{
    [Fact]
    public void ExplicitAdapterClassificationSurvivesNormalizationWithoutExceptionDetails()
    {
        var marker = new TransientActorExecutionException();
        marker.Data["private"] = "adapter details";
        var setup = Normalize(setup: marker);
        var handle = Normalize(handle: marker);
        Assert.True(setup.IsTransientExecution);
        Assert.True(handle.IsTransientExecution);
        Assert.Equal("transient_setup", setup.Primary!.Classification);
        Assert.Equal("transient_handle", handle.Primary!.Classification);
        Assert.Empty(handle.Primary.Diagnostic);
        Assert.Empty(handle.Primary.Metadata);
        Assert.False(Normalize(handle: new IOException(marker.Message)).IsTransientExecution);
        Assert.False(Normalize(handle: new OperationCanceledException()).IsTransientExecution);
        var partialCleanup = Normalize(handle: marker, cleanup: new IOException("private cleanup"));
        Assert.False(partialCleanup.IsTransientExecution);
        Assert.Equal("cleanup", Assert.Single(partialCleanup.Cleanup).Classification);
    }

    private static NormalizedFaultReport Normalize(Exception? setup = null, Exception? handle = null, Exception? cleanup = null) =>
        NormalizedFaultReport.FromAttempt(new AttemptObservation<int>(false, default, setup, handle, cleanup), null);
}
