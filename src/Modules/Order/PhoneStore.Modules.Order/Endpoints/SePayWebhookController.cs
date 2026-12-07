using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.Extensions.Options;
using PhoneStore.Modules.Order.Application.Payments;

namespace PhoneStore.Modules.Order.Endpoints;

[ApiController]
[AllowAnonymous]
[Route("api/v1/payments/sepay")]
public sealed class SePayWebhookController(PaymentService payments, IOptions<SePayOptions> options) : ControllerBase
{
    [HttpPost("ipn")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> Receive(
        [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] SePayGatewayIpn? notification,
        CancellationToken cancellationToken)
    {
        if (!options.Value.MatchesIpnSecret(Request.Headers["X-Secret-Key"].ToString()))
            return Unauthorized();

        if (notification is not null)
            await payments.ReconcileSePayGatewayAsync(notification, cancellationToken);
        return Ok(new { success = true });
    }
}
