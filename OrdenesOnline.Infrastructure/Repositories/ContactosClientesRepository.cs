using System.Data;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using OrdenesOnline.Domain.DTO;
using OrdenesOnline.Domain.entities;
using OrdenesOnline.Domain.interfaces;
using OrdenesOnline.Infrastructure.Persistence;

namespace OrdenesOnline.Infrastructure.Repositories;

public sealed class ContactosClientesRepository(OpersabContactosDbContext db, AppDbContext app,
    IRepresentantesConfiguracionRepository configuration) : IContactosClientesRepository
{
    public async Task<PaginaContactoClienteRegistro> ListarAsync(int representanteId, string busqueda, int pagina,
        int tamanoPagina, CancellationToken ct)
    {
        var gestores = await GestoresActivosAsync(representanteId, ct);
        if (gestores.Length == 0) return new(1, 0, []);
        var query = Visibles(gestores).AsNoTracking();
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

        return new(pagina, total, clientes.Select(Project).ToArray());
    }

    public async Task<string> LeerCorreoParaEditarAsync(int representanteId, string cosabcli, string revision, CancellationToken ct)
    {
        var gestores = await GestoresActivosAsync(representanteId, ct);
        var row = await FindEditableAsync(Visibles(gestores).AsNoTracking(), cosabcli, revision, ct);
        return row.Emailcli;
    }

    public Task<ContactoClienteRegistro> ActualizarAsync(int representanteId, string cosabcli, string revision,
        string? emailcli, string? nucel, CancellationToken ct) => configuration.TransactionAsync(false, async token =>
    {
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, token);
        var gestores = await GestoresActivosAsync(representanteId, token);
        var row = await FindEditableAsync(Visibles(gestores), cosabcli, revision, token);

        if (emailcli is not null) row.Emailcli = emailcli;
        if (nucel is not null) row.Nucel = nucel;
        await db.SaveChangesAsync(token);
        await tx.CommitAsync(token);
        return Project(row);
    }, ct);

    private static async Task<ClienteContacto> FindEditableAsync(IQueryable<ClienteContacto> query,
        string cosabcli, string revision, CancellationToken ct)
    {
        var row = await query.SingleOrDefaultAsync(x => x.Cosabcli == cosabcli, ct)
            ?? throw new RepresentantesBusinessException("El cliente no está disponible dentro de su cartera.", 404);
        if (!string.Equals(revision, GetRevision(row), StringComparison.Ordinal))
            throw new RepresentantesBusinessException("Los datos de contacto cambiaron. Actualice la lista antes de editarlos.", 409);
        return row;
    }

    private IQueryable<ClienteContacto> Visibles(string[] gestores) => db.Clientes.Where(x =>
        x.Estado != "9" && (x.TipoPersona == "1" || x.Mancomunado == "M" || x.Mancomunado == "S") && gestores.Contains(x.Gestor));

    private async Task<string[]> GestoresActivosAsync(int representanteId, CancellationToken ct)
    {
        var gestores = await app.Representantes.AsNoTracking()
            .Where(r => r.RepresentanteId == representanteId && r.Activo)
            .Select(r => app.RepresentanteGestores.Where(g => g.RepresentanteId == r.RepresentanteId && g.Activo)
                .Select(g => g.CodigoGestor).ToList())
            .SingleOrDefaultAsync(ct)
            ?? throw new RepresentantesBusinessException("El usuario autenticado ya no está activo.", 401);
        return gestores.Select(g => g.Trim()).Where(g => g.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
    }

    private static ContactoClienteRegistro Project(ClienteContacto x) =>
        new(x.Cosabcli.Trim(), x.Nombres.Trim(), x.ApellidoPaterno.Trim(), x.ApellidoMaterno.Trim(),
            Cliente.IsJointAccount(x.Mancomunado), x.Descripcion.Trim(), x.Emailcli, x.Nucel, true, GetRevision(x));

    private static string GetRevision(ClienteContacto x) =>
        Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new[] { x.Cosabcli, x.Emailcli, x.Nucel })));
}
