using Ams.Infrastructure.Logging;
using Microsoft.Extensions.Options;

namespace Ams.UnitTests.Logging;

public class SensitiveDataMaskerTests
{
    private static SensitiveDataMasker Create(int maxLength = 8192, params string[] extra)
    {
        var options = new LoggingOptions { MaxPayloadLength = maxLength };
        foreach (var field in extra)
        {
            options.AdditionalSensitiveFields.Add(field);
        }

        return new SensitiveDataMasker(Options.Create(options));
    }

    [Fact]
    public void Masks_sensitive_fields_at_any_depth()
    {
        var masked = Create().MaskJson("""{"userName":"admin","password":"p@ss","nested":{"refreshToken":"abc","items":[{"apiKey":"k","name":"x"}]}}""");

        Assert.Equal("""{"userName":"admin","password":"***","nested":{"refreshToken":"***","items":[{"apiKey":"***","name":"x"}]}}""", masked);
    }

    [Fact]
    public void Does_not_mask_ordinary_fields_that_merely_contain_short_fragments()
    {
        var masked = Create().MaskJson("""{"shippingAddress":"Main St","footprint":"A4"}""");

        Assert.Equal("""{"shippingAddress":"Main St","footprint":"A4"}""", masked);
    }

    [Fact]
    public void Masks_configured_extra_fields() =>
        Assert.Equal("""{"nationalId":"***"}""", Create(8192, "NationalId").MaskJson("""{"nationalId":"123"}"""));

    [Fact]
    public void Never_logs_raw_non_json_text()
    {
        var masked = Create().MaskJson("password=secret");

        Assert.DoesNotContain("secret", masked, StringComparison.Ordinal);
    }

    [Fact]
    public void Truncates_long_payloads()
    {
        var masked = Create(maxLength: 20).MaskJson("""{"description":"aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa"}""");

        Assert.EndsWith("...[truncated]", masked, StringComparison.Ordinal);
    }

    [Fact]
    public void Masks_query_string_values() =>
        Assert.Equal("?page=1&access_token=***", Create().MaskQueryString("?page=1&access_token=xyz"));
}
