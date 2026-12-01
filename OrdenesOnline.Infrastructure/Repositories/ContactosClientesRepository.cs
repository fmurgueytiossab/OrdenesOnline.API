using System.Data;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using OrdenesOnline.Domain.DTO;
using OrdenesOnline.Domain.entities;
using OrdenesOnline.Domain.interfaces;
using OrdenesOnline.Infrastructure.Persistence;

namespace OrdenesOnline.Infrastructure.Repositories;

public sealed class ContactosClientesRepository(OpersabContactosDbContext db, AppDbContext app,
    IRepresentantesConfiguracionRepository configuration, IConfiguration settings) : IContactosClientesRepository
{
    public async Task<PaginaContactoClienteRegistro> ListarAsync(int representanteId, string busqueda, int pagina,
        int tamanoPagina, CancellationToken ct)
    {
        var scope = await GetScopeAsync(representanteId, ct);
        var query = Visibles(scope).AsNoTracking();
        foreach (var term in busqueda.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            query = query.Where(x => x.Nombres.Contains(term) || x.ApellidoPaterno.Contains(term) ||
                x.ApellidoMaterno.Contains(term) || x.Descripcion.Contains(term) || x.Cosabcli.Contains(term));
        }

        var total = await query.CountAsync(ct);
        var lastPage = Math.Max(1, (int)Math.Ceiling((double)total / tamanoPagina));
        pagina = Math.Min(pagina, lastPage);
        var clientes = await query.OrderBy(x => x.Mancomunado == "M" || x.Mancomunado == "S" ? x.Descripcion : x.ApellidoPaterno)
            .ThenBy(x => x.ApellidoMaterno).ThenBy(x => x.Nombres).ThenBy(x => x.Cosabcli)
            .Skip((pagina - 1) * tamanoPagina).Take(tamanoPagina).ToListAsync(ct);

        return new(pagina, total, clientes.Select(x => Project(x, scope)).ToArray());
    }

    public async Task<string> LeerCorreoParaEditarAsync(int representanteId, string cosabcli, string revision, CancellationToken ct)
    {
        var scope = await GetScopeAsync(representanteId, ct);
        var row = await FindEditableAsync(Visibles(scope).AsNoTracking(), scope, cosabcli, revision, ct);
        return row.Emailcli;
    }

    public Task<ContactoClienteRegistro> ActualizarAsync(int representanteId, string cosabcli, string revision,
        string? emailcli, string? nucel, CancellationToken ct) => configuration.TransactionAsync(false, async token =>
    {
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, token);
        var scope = await GetScopeAsync(representanteId, token);
        var row = await FindEditableAsync(Visibles(scope), scope, cosabcli, revision, token);

        if (emailcli is not null) row.Emailcli = emailcli;
        if (nucel is not null) row.Nucel = nucel;
        await db.SaveChangesAsync(token);
        await tx.CommitAsync(token);
        return Project(row, scope);
    }, ct);

    private static async Task<ClienteContacto> FindEditableAsync(IQueryable<ClienteContacto> query, Scope scope,
        string cosabcli, string revision, CancellationToken ct)
    {
        var row = await query.SingleOrDefaultAsync(x => x.Cosabcli == cosabcli, ct)
            ?? throw new RepresentantesBusinessException("El cliente no está disponible dentro de su cartera.", 404);
        if (!scope.CanEdit(row.Gestor))
            throw new RepresentantesBusinessException("Tiene permiso de consulta para este cliente. Su cartera no permite editar el contacto.", 403);
        if (!string.Equals(revision, GetRevision(row), StringComparison.Ordinal))
            throw new RepresentantesBusinessException("Los datos de contacto cambiaron. Actualice la lista antes de editarlos.", 409);
        return row;
    }

    private IQueryable<ClienteContacto> Visibles(Scope scope)
    {
        var query = db.Clientes.Where(x => x.Estado != "9" && (x.TipoPersona == "1" || x.Mancomunado == "M" || x.Mancomunado == "S"));
        return scope.ConsultaGlobal ? query : query.Where(x => scope.Consulta.Contains(x.Gestor));
    }

    private async Task<Scope> GetScopeAsync(int representanteId, CancellationToken ct)
    {
        if (bool.TryParse(settings["Representantes:UsarGestoresExplicitos"], out var enabled) && enabled)
        {
            var config = await configuration.ReadAsync(ct);
            var access = CarteraPolicy.Resolve(config, representanteId);
            if (access.Consulta.Count == 0)
                throw new RepresentantesBusinessException("El usuario autenticado ya no está activo.", 401);

            return new(CarteraPolicy.Gestores(config, access.Consulta), CarteraPolicy.Gestores(config, access.Ingresar),
                access.ConsultaGlobalClientes);
        }

        var references = await RepresentanteClientScopeRepository.GetActiveReferenceCodesAsync(app, representanteId, ct)
            ?? throw new RepresentantesBusinessException("El usuario autenticado ya no está activo.", 401);
        var gestores = references.Length == 0 ? [] : (await db.Clientes.AsNoTracking()
                .Where(x => references.Contains(x.Cosabcli)).Select(x => x.Gestor).Distinct().ToListAsync(ct))
            .Select(x => x.Trim()).Where(x => x.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        return new(gestores, gestores, false);
    }

    private static ContactoClienteRegistro Project(ClienteContacto x, Scope scope) =>
        new(x.Cosabcli.Trim(), x.Nombres.Trim(), x.ApellidoPaterno.Trim(), x.ApellidoMaterno.Trim(),
            Cliente.IsJointAccount(x.Mancomunado), x.Descripcion.Trim(), x.Emailcli, x.Nucel, scope.CanEdit(x.Gestor), GetRevision(x));

    private static string GetRevision(ClienteContacto x) =>
        Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new[] { x.Cosabcli, x.Emailcli, x.Nucel })));

    private sealed record Scope(string[] Consulta, string[] Edicion, bool ConsultaGlobal)
    {
        public bool CanEdit(string gestor) => Edicion.Contains(gestor.Trim(), StringComparer.OrdinalIgnoreCase);
    }
}
