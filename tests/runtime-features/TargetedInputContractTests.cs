using DSharp.Runtime;
using Xunit;

namespace DSharp.Runtime.Tests;

public sealed class TargetedInputContractTests
{
    [Fact]
    public void DecodesAcceptedRecordBytesWithoutChangingTheExistingIdentity()
    {
        var schema = new JsonScalarRecordSchema([new("count", JsonRecordFieldKind.Integer), new("text", JsonRecordFieldKind.NullableString)]);
        var old = TargetedJsonContract<Message>.Record("request-v1", schema, Project);
        var input = TargetedJsonContract<Message>.InputRecord("request-v1", schema, Project,
            value => new((int)value.ValueAt(0)!, (string?)value.ValueAt(1)));
        Assert.Equal(old.Metadata.Bytes, input.Metadata.Bytes);
        Assert.False(old.CanDecode);
        Assert.True(input.CanDecode);
        foreach (var message in new Message[] { new(12, "value"), new(-4, null) })
            Assert.Equal(message, input.Decode(old.Encode(message)));
        Assert.Throws<InvalidOperationException>(() => input.Decode("{\"count\":\"wrong\",\"text\":null}"u8.ToArray()));
        Assert.Throws<InvalidOperationException>(() => input.Decode("{\"count\":3}"u8.ToArray()));

        static object?[] Project(Message message) => [message.Count, message.Text];
    }

    [Fact]
    public void RequiresTheUnitJsonObject()
    {
        var unit = TargetedJsonContract<Unit>.Unit("unit-v1");
        Assert.Equal(default(Unit), unit.Decode(unit.Encode(default)));
        Assert.Throws<InvalidOperationException>(() => unit.Decode("null"u8.ToArray()));
        Assert.Throws<InvalidOperationException>(() => unit.Decode("{\"ignored\":true}"u8.ToArray()));
    }

    private sealed record Message(int Count, string? Text);
    private readonly record struct Unit;
}
