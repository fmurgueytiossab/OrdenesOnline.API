using OrdenesOnline.Domain.DTO;

namespace OrdenesOnline.Domain.interfaces;

public interface ISaldoClienteBvlRepository
{
    Task<SaldosClienteBvlDTO?> ConsultarSaldosAsync(string cosabcli, DateOnly fecha, CancellationToken ct);

    Task<TenenciaClienteBvlRegistro?> ConsultarTenenciaAsync(string cosabcli, string instrumento, DateOnly fecha,
        CancellationToken ct);
}

public sealed record TenenciaClienteBvlRegistro(bool EsBono, decimal TenenciaBase, decimal ComprasPendientes,
    decimal VentasPendientes);
