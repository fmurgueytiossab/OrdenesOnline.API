using OrdenesOnline.Domain.DTO;
using OrdenesOnline.Domain.entities;

namespace OrdenesOnline.Domain.interfaces;

public interface IRepresentantesConfiguracionRepository
{
    Task<ConfiguracionRepresentantes> ReadAsync(CancellationToken ct);
    Task<T> TransactionAsync<T>(bool administracion, Func<CancellationToken, Task<T>> action, CancellationToken ct);
    Task SaveAsync(int actorId, CambioRepresentante cambio, CancellationToken ct);
    Task<IReadOnlyList<RepresentanteConfiguracionAuditoria>> AuditAsync(CancellationToken ct);
}
public interface IOpersabRepresentantesRepository
{
    Task<T> ReadConsistentAsync<T>(Func<CancellationToken,Task<T>> action,CancellationToken ct);
    Task<IReadOnlyList<GestorCatalogoDTO>> GestoresAsync(CancellationToken ct);
    Task<InstrumentoRentaDTO> InstrumentoAsync(string instrumento, CancellationToken ct);
    Task<CarteraClienteDTO?> CarteraClienteAsync(string cosabcli, CancellationToken ct);
}
public interface IPropuestaResponsablesService
{
    bool Enabled { get; }
    Task<ResponsablesPropuestaDTO> GetAsync(int actorId, string cosabcli, string instrumento, CancellationToken ct);
    Task SaveAsync(int actorId, Propuesta propuesta, SeleccionResponsables seleccion, CancellationToken ct);
}
