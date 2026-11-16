namespace OrdenesOnline.Domain.interfaces;

public sealed record PropuestaSolicitud(int PropuestaId, string Huella, Guid? EnvelopeId, bool EnvioConfirmado);

public interface IPropuestaSolicitudRepository
{
    Task<PropuestaSolicitud?> FindAsync(int actorId, Guid solicitudId, CancellationToken ct);
}

public sealed class PropuestaSolicitudDuplicadaException(Exception inner)
    : Exception("La solicitud ya tiene una propuesta registrada.", inner);
