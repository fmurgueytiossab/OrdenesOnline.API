using OrdenesOnline.Domain.entities;

namespace OrdenesOnline.Domain.interfaces;

public interface IPropuestaSeguimientoRepository
{
    Task<MarcarPropuestaIngresadaStatus> MarkEnteredAsync(
        int representanteId, int propuestaId, CancellationToken cancellationToken = default);

    Task<CancelarPropuestaStatus> CancelarAsync(int representanteId, int propuestaId,
        Func<SobreParaCancelar, CancellationToken, Task> cancelarSobre, CancellationToken cancellationToken);

    // Devuelve las órdenes que el representante puede cancelar por su rol.
    Task<PropuestaSeguimientoSnapshot> GetAsync(
        int representanteId,
        DateTime startUtc, DateTime endUtc,
        CancellationToken cancellationToken = default);
}
