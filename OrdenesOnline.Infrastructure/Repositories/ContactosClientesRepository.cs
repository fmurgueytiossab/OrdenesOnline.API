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
    IRepresentantesConfiguracionRepository configuration, TimeProvider clock) : IContactosClientesRepository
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

        var codigosMancomunados = clientes.Where(x => Cliente.IsJointAccount(x.Mancomunado)).Select(x => x.Cosabcli).ToArray();
        var firmantes = codigosMancomunados.Length == 0 ? [] : await OrdenarFirmantes(db.Firmantes.AsNoTracking())
            .Where(x => codigosMancomunados.Contains(x.Cosabcli)).ToListAsync(ct);
        var firmantesPorCliente = firmantes.ToLookup(x => x.Cosabcli.TrimEnd(), StringComparer.OrdinalIgnoreCase);
        return new(pagina, total, clientes.Select(x => Project(x, firmantesPorCliente[x.Cosabcli.TrimEnd()])).ToArray());
    }

    public async Task<string> LeerCorreoParaEditarAsync(int representanteId, string cosabcli, string revision, CancellationToken ct)
    {
        var gestores = await GestoresActivosAsync(representanteId, ct);
        var (row, _) = await FindEditableAsync(Visibles(gestores).AsNoTracking(), db.Firmantes.AsNoTracking(), cosabcli, revision, ct);
        return row.Emailcli;
    }

    public Task<ContactoClienteRegistro> ActualizarAsync(int representanteId, string cosabcli, string revision,
        string? emailcli, string? nucel, IReadOnlyList<CambioCelularFirmante> celularesFirmantes, CancellationToken ct) =>
        configuration.TransactionAsync(false, async token =>
    {
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, token);
        try
        {
            var gestores = await GestoresActivosAsync(representanteId, token);
            var (row, firmantes) = await FindEditableAsync(Visibles(gestores), db.Firmantes, cosabcli, revision, token);
            if (celularesFirmantes.Count > 0) ActualizarFirmantes(row, firmantes, celularesFirmantes);
            if (emailcli is not null) row.Emailcli = emailcli;
            if (nucel is not null) row.Nucel = nucel;
            var auditoria = CrearAuditoriaContacto(representanteId, row, firmantes);
            if (auditoria is not null)
            {
                await db.SaveChangesAsync(token);
                app.AuditoriaRepresentantes.Add(auditoria);
                await app.SaveChangesAsync(token);
            }
            await tx.CommitAsync(token);
            return Project(row, firmantes);
        }
        finally
        {
            db.ChangeTracker.Clear();
        }
    }, ct);

    private RepresentanteConfiguracionAuditoria? CrearAuditoriaContacto(int representanteId, ClienteContacto cliente,
        IReadOnlyList<FirmanteContacto> firmantes)
    {
        var campos = new List<string>(3);
        var fila = db.Entry(cliente);
        if (fila.Property(x => x.Emailcli).IsModified) campos.Add("clientes.emailcli");
        if (fila.Property(x => x.Nucel).IsModified) campos.Add("clientes.nucel");

        var firmantesEditados = firmantes.Where(x => db.Entry(x).Property(f => f.Nucel).IsModified)
            .Select(x => new { x.Item, TipoApo = x.TipoApo.Trim() })
            .ToArray();
        if (firmantesEditados.Length > 0) campos.Add("clientes_apoderados.nucel");
        if (campos.Count == 0) return null;

        return new()
        {
            ActorRepresentanteId = representanteId,
            Entidad = "contacto-cliente",
            Clave = cliente.Cosabcli.Trim(),
            FechaUtc = clock.GetUtcNow().UtcDateTime,
            DespuesJson = JsonSerializer.Serialize(new { Campos = campos, Firmantes = firmantesEditados })
        };
    }

    private static async Task<(ClienteContacto Cliente, List<FirmanteContacto> Firmantes)> FindEditableAsync(
        IQueryable<ClienteContacto> query, IQueryable<FirmanteContacto> firmantes,
        string cosabcli, string revision, CancellationToken ct)
    {
        var row = await query.SingleOrDefaultAsync(x => x.Cosabcli == cosabcli, ct)
            ?? throw new RepresentantesBusinessException("El cliente no está disponible dentro de su cartera.", 404);
        var filas = Cliente.IsJointAccount(row.Mancomunado)
            ? await OrdenarFirmantes(firmantes).Where(x => x.Cosabcli == cosabcli).ToListAsync(ct) : [];
        if (!string.Equals(revision, GetRevision(row, filas), StringComparison.Ordinal))
            throw new RepresentantesBusinessException("Los datos de contacto cambiaron. Actualice la lista antes de editarlos.", 409);
        return (row, filas);
    }

    private static void ActualizarFirmantes(ClienteContacto cliente, List<FirmanteContacto> firmantes,
        IReadOnlyList<CambioCelularFirmante> celulares)
    {
        if (!Cliente.IsJointAccount(cliente.Mancomunado))
            throw new RepresentantesBusinessException("Solo se pueden editar firmantes de cuentas mancomunadas.", 400);

        var filas = firmantes.ToDictionary(x => (x.Item, x.TipoApo.Trim()));
        var cambios = celulares.ToDictionary(x => (x.Item, x.TipoApo), x => x.Nucel);
        if (!cambios.Keys.All(filas.ContainsKey))
            throw new RepresentantesBusinessException("El firmante indicado no pertenece a esta cuenta.", 400);

        var numerosRepetidos = filas.Select(x => cambios.TryGetValue(x.Key, out var valor) ? valor : TelefonoContacto.ParaFirma(x.Value.Nucel))
            .Where(x => !string.IsNullOrEmpty(x))
            .GroupBy(x => x, StringComparer.Ordinal)
            .Where(x => x.Count() > 1)
            .Select(x => x.Key)
            .ToHashSet(StringComparer.Ordinal);
        if (cambios.Values.Any(numerosRepetidos.Contains))
            throw new RepresentantesBusinessException("Cada firmante debe tener un celular distinto.", 400);

        foreach (var (clave, numero) in cambios) filas[clave].Nucel = numero;
    }

    private static IOrderedQueryable<FirmanteContacto> OrdenarFirmantes(IQueryable<FirmanteContacto> query) =>
        query.OrderBy(x => x.Item).ThenBy(x => x.TipoApo);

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

    private static ContactoClienteRegistro Project(ClienteContacto x, IEnumerable<FirmanteContacto> firmantes) =>
        new(x.Cosabcli.Trim(), x.Nombres.Trim(), x.ApellidoPaterno.Trim(), x.ApellidoMaterno.Trim(),
            Cliente.IsJointAccount(x.Mancomunado), x.Descripcion.Trim(), x.Emailcli, x.Nucel, true, GetRevision(x, firmantes))
        {
            Firmantes = firmantes.Select(f => new FirmanteContactoRegistro(f.Item, f.TipoApo.Trim(),
                Cliente.NombreCompleto(f.Nombres, f.ApellidoPaterno, f.ApellidoMaterno), f.Nucel)).ToArray()
        };

    private static string GetRevision(ClienteContacto x, IEnumerable<FirmanteContacto> firmantes) =>
        Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new
        {
            x.Cosabcli, x.Mancomunado, x.Emailcli, x.Nucel,
            Firmantes = firmantes.Select(f => new { f.Item, f.TipoApo, f.Nombres, f.ApellidoPaterno, f.ApellidoMaterno, f.Nucel })
        })));
}
