using System.Net;
using System.Net.Http.Headers;
using GameOver.Host.IntegrationTests.Identity;

namespace GameOver.Host.IntegrationTests.Families;

// Proves a request of another family gets 404. Each call sends its own request with its own Authorization header and
// never changes the default headers of host.Client.
internal static class CrossFamily
{
    private static CancellationToken Cancellation => TestContext.CurrentContext.CancellationToken;

    extension(TokenTestHost host)
    {
        public async Task AssertNotFoundForOtherFamilyParent(Func<HttpRequestMessage> request)
        {
            var parent = await host.CreateParentOfOtherFamily();

            using var response = await host.Send(request(), parent.Token);

            response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        }

        public async Task AssertNotFoundForOtherFamilyDevice(Func<HttpRequestMessage> request)
        {
            var device = await host.CreateDevice(Guid.NewGuid());

            using var response = await host.Send(request(), device.Token);

            response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        }

        public async Task AssertOtherFamilyParentSeesNone(Func<HttpRequestMessage> request, IEnumerable<Guid> ownRowIds)
        {
            var ids = ownRowIds.ToList();
            ids.ShouldNotBeEmpty("an empty row list proves nothing");
            var parent = await host.CreateParentOfOtherFamily();

            using var response = await host.Send(request(), parent.Token);
            var body = await response.Content.ReadAsStringAsync(Cancellation);

            response.StatusCode.ShouldBe(HttpStatusCode.OK);
            foreach (var id in ids)
                body.ShouldNotContain(id.ToString("D"));
        }

        private async Task<TestParent> CreateParentOfOtherFamily()
        {
            var parent = await host.CreateParent();
            await FamilyMemberDatabase.Add(
                host.Database.ConnectionString,
                Guid.NewGuid(),
                parent.ParentId,
                Cancellation
            );
            return parent;
        }

        private async Task<HttpResponseMessage> Send(HttpRequestMessage message, string token)
        {
            using (message)
            {
                message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
                return await host.Client.SendAsync(message, Cancellation);
            }
        }
    }
}
