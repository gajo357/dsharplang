using System.Text;
using DSharp.Runtime;
using Xunit;

namespace DSharp.Runtime.Tests.Features;

public sealed class JsonCollectionEncodeTests
{
    private static byte[] Bytes(string value) => Encoding.UTF8.GetBytes(value);
    private static JsonFieldValue Tree(string value) => JsonFieldValueCodec.Decode(Bytes(value)).Value;

    [Fact]
    public void ShapeCheckedEncoding()
    {
        var shape = JsonCollectionShape.Map(JsonCollectionShape.List(JsonCollectionShape.Nullable(JsonCollectionShape.Decimal())));
        const string input = "{\"a\":[9007199254740993.125,null,1.2300],\"b\":[]}";
        var value = Tree(input);
        var encoded = JsonCollectionCodec.Encode(shape, value);
        Assert.True(encoded.IsSuccess); Assert.Equal(input, Encoding.UTF8.GetString(encoded.Value));
        encoded.Value[0] = 0;
        var second = JsonCollectionCodec.Encode(shape, value);
        Assert.True(second.IsSuccess); Assert.Equal(input, Encoding.UTF8.GetString(second.Value));
        Assert.True(JsonCollectionCodec.Decode(shape, second.Value).IsSuccess);
        var failure = JsonCollectionCodec.Encode(shape, Tree("{\"secret\":[0,1e-29,\"secret-value\"]}"));
        Assert.Equal(new JsonScalarError(JsonScalarErrorCode.InvalidDecimal, "$[0][1]"), failure.Error);
        Assert.Throws<InvalidOperationException>(() => failure.Value);
        Assert.DoesNotContain("secret", failure.Error.ToString());
        Assert.Equal(new JsonScalarError(JsonScalarErrorCode.TypeMismatch, "$[0][0]"), JsonCollectionCodec.Encode(shape, Tree("{\"x\":[false]}")).Error);
        var fields = new JsonScalarRecordSchema([new("name", JsonRecordFieldKind.String)]);
        var unionSchema = new JsonTaggedUnionSchema([new("One", fields), new("Empty")]);
        var unions = JsonCollectionShape.List(JsonCollectionShape.Map(JsonCollectionShape.Union(unionSchema)));
        const string valid = "[{\"x\":{\"case\":\"One\",\"value\":{\"name\":\"A\"}}}]";
        var unionResult = JsonCollectionCodec.Encode(unions, Tree(valid));
        Assert.True(unionResult.IsSuccess); Assert.Equal(valid, Encoding.UTF8.GetString(unionResult.Value));
        Assert.True(JsonCollectionCodec.Decode(unions, unionResult.Value).IsSuccess);
        Assert.Equal(new JsonScalarError(JsonScalarErrorCode.MissingField, "$[0][0][\"value\"][\"name\"]"),
            JsonCollectionCodec.Encode(unions, Tree("[{\"secret\":{\"case\":\"One\",\"value\":{}}}]")).Error);
        Assert.Throws<ArgumentNullException>(() => JsonCollectionCodec.Encode(null!, value));
        Assert.Throws<ArgumentNullException>(() => JsonCollectionCodec.Encode(shape, null!));
    }
}
