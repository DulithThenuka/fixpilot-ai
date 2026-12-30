using FixPilot.API.Services;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Logging.Abstractions;

namespace FixPilot.Tests;

public sealed class MfaTotpServiceTests
{
    [Fact]
    public void Verify_accepts_the_rfc6238_sha1_vector_with_six_digits()
    {
        var service = new MfaTotpService(
            new EphemeralDataProtectionProvider(NullLoggerFactory.Instance));
        var protectedSecret = service.Protect("GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ");

        Assert.True(service.Verify(
            protectedSecret,
            "287082",
            DateTimeOffset.FromUnixTimeSeconds(59)));
    }

    [Theory]
    [InlineData("28708")]
    [InlineData("28708x")]
    [InlineData("942870")]
    public void Verify_rejects_malformed_or_incorrect_codes(string code)
    {
        var service = new MfaTotpService(
            new EphemeralDataProtectionProvider(NullLoggerFactory.Instance));
        var protectedSecret = service.Protect("GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ");

        Assert.False(service.Verify(
            protectedSecret,
            code,
            DateTimeOffset.FromUnixTimeSeconds(59)));
    }
}
