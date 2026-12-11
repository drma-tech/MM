using MM.Common.Models.Auth;
using MM.WEB.Api.Core;

namespace MM.WEB.Api.Modules.Cosmos.Anonymous
{
    public class PublicLoginApi(IHttpClientFactory factory) : ApiCosmos<AuthLogin>(factory, ApiType.Anonymous, key: null, [], ApiContext.Default.AuthLogin)
    {
        public async Task SendEmail(string? email, string? reference, CancellationToken cancellationToken)
        {
            //todo: send email by body
            await PostAsync($"public/login/email?email={email}&reference={reference ?? "error"}", cancellationToken);
        }

        public async Task<string?> StatusEmail(string? reference, CancellationToken cancellationToken)
        {
            return await GetStringAsync($"public/login/status?reference={reference ?? "error"}", cancellationToken);
        }
    }
}
