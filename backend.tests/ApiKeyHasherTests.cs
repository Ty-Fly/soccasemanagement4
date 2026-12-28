using backend.Services.Ingest;

namespace backend.Tests;

public sealed class ApiKeyHasherTests
{
    [Fact]
    public void HashReturnsSha256HexDigest()
    {
        Assert.Equal(
            "BA7816BF8F01CFEA414140DE5DAE2223B00361A396177A9CB410FF61F20015AD",
            ApiKeyHasher.Hash("abc"));
    }
}
