using OrdenesOnline.Domain.DTO;
using OrdenesOnline.Domain.entities;
using OrdenesOnline.Domain.interfaces;

namespace OrdenesOnline.Application.Services;

public sealed class ValorService
{
    private readonly IValorRepository _repository;

    public ValorService(IValorRepository repository)
    {
        _repository = repository;
    }

    public Task<IEnumerable<Valor>> GetAll(CancellationToken cancellationToken = default) =>
        _repository.GetAllAsync(cancellationToken);

    public async Task ValidarMonedaCompraPorMontoAsync(
        string tipo, int cantidad, decimal? monto, string instrumento, string moneda, CancellationToken ct)
    {
        if (!PresupuestoCompra.Aplica(tipo, cantidad)) return;
        if (!PresupuestoCompra.MontoValido(monto))
            throw new RepresentantesBusinessException("Indique un monto máximo positivo con hasta dos decimales, dentro del límite admitido.", 400);

        var monedas = await MonedasPorTickerAsync([instrumento], ct);
        if (!monedas.TryGetValue(instrumento.Trim(), out var esperada))
            throw new RepresentantesBusinessException("El ticker no tiene una moneda única admitida para la compra por monto.", 400);
        if (esperada != NormalizarMoneda(moneda))
            throw new RepresentantesBusinessException($"El monto máximo debe estar en {esperada}, la moneda del ticker.", 400);
    }

    public async Task<IReadOnlyDictionary<string, string>> MonedasPorTickerAsync(
        IEnumerable<string> instrumentos, CancellationToken ct)
    {
        var monedas = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var tickers = instrumentos.Select(ticker => ticker.Trim().ToUpperInvariant()).Distinct().ToArray();
        if (tickers.Length == 0) return monedas;

        var valores = await _repository.GetMonedasAsync(tickers, ct);
        foreach (var ticker in valores.GroupBy(valor => valor.Mnemo.Trim(), StringComparer.OrdinalIgnoreCase))
        {
            var codigos = ticker.Select(valor => valor.Comon).Distinct().Take(2).ToArray();
            if (codigos.Length == 1 && NormalizarMoneda(codigos[0]) is { } codigo)
                monedas.Add(ticker.Key, codigo);
        }
        return monedas;
    }

    private static string? NormalizarMoneda(string moneda) => moneda.Trim().ToUpperInvariant() switch
    {
        "01" or "PEN" or "SOLES" => "PEN",
        "02" or "USD" or "DÓLARES" or "DOLARES" => "USD",
        _ => null
    };
}
