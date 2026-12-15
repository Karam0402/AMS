using System.Net;
using Microsoft.AspNetCore.Hosting;

namespace Ams.IntegrationTests;

[Collection(ApiCollection.Name)]
public class SwaggerTests(AmsApiFixture fixture)
{
    [Theory]
    [InlineData("/swagger/index.html")]
    [InlineData("/openapi/v1.json")]
    public async Task Swagger_loads_without_sign_in_in_development(string path)
    {
        await using var factory = fixture.Factory.WithWebHostBuilder(b => b.UseEnvironment("Development"));

        var response = await factory.CreateClient().GetAsync(path);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }
}
