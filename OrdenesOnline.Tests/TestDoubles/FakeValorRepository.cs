using OrdenesOnline.Domain.entities;
using OrdenesOnline.Domain.interfaces;

namespace OrdenesOnline.Tests.TestDoubles;

internal sealed class FakeValorRepository(params string[] monedas) : IValorRepository
{
    public Task<IEnumerable<Valor>> GetAllAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IEnumerable<Valor>>([]);

    public Task<IReadOnlyList<Valor>> GetMonedasAsync(string[] tickers, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<Valor>>(tickers.Contains("ABC")
            ? monedas.Select(codigo => new Valor { Mnemo = "ABC", Comon = codigo }).ToArray()
            : []);
}
