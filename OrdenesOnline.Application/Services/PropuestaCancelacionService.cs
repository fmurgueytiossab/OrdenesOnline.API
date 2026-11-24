using Microsoft.Extensions.Logging;
using OrdenesOnline.Domain.entities;
using OrdenesOnline.Domain.interfaces;

namespace OrdenesOnline.Application.Services;

public sealed class PropuestaCancelacionService(IPropuestaSeguimientoRepository propuestas,
    DocuSignClient client, DocuSignOptions options, ILogger<PropuestaCancelacionService> logger)
{
    public async Task<CancelarPropuestaStatus> Cancelar(int representanteId, int propuestaId, CancellationToken ct)
    {
        try
        {
            return await propuestas.CancelarAsync(representanteId, propuestaId, CancelarSobre, ct);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested
            && ex is HttpRequestException or OperationCanceledException)
        {
            logger.LogWarning("Cancelación DocuSign no confirmada para propuesta {PropuestaId}, tipo {ErrorType}.",
                propuestaId, ex.GetType().Name);
            return CancelarPropuestaStatus.DocuSignNoConfirmado;
        }
    }

    private async Task CancelarSobre(SobreParaCancelar sobre, CancellationToken ct)
    {
        if (sobre.EstadoSobre is "completed" or "declined" or "voided") return;
        if (sobre.AccountId != options.AccountId)
            throw new HttpRequestException("El sobre pertenece a otra cuenta de DocuSign.");

        await client.CancelOpenEnvelope(sobre.EnvelopeId, ct);
    }
}
