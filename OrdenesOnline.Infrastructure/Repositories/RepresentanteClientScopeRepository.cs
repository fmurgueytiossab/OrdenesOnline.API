using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using OrdenesOnline.Domain.entities;
using OrdenesOnline.Domain.interfaces;
using OrdenesOnline.Infrastructure.Persistence;

namespace OrdenesOnline.Infrastructure.Repositories;

public sealed class RepresentanteClientScopeRepository : IRepresentanteClientScopeRepository
{
    private readonly AppDbContext _appContext;
    private readonly OpersabDbContext _opersabContext;
    private readonly IRepresentantesConfiguracionRepository? _configuration;
    private readonly bool _explicit;

    public RepresentanteClientScopeRepository(
        AppDbContext appContext,
        OpersabDbContext opersabContext,
        IRepresentantesConfiguracionRepository? configuration = null,
        IConfiguration? settings = null)
    {
        _appContext = appContext;
        _opersabContext = opersabContext;
        _configuration = configuration;
        _explicit = bool.TryParse(settings?["Representantes:UsarGestoresExplicitos"],out var enabled)&&enabled;
    }

    public async Task<RepresentanteClientScope> GetAsync(
        int representanteId,
        CancellationToken cancellationToken = default)
    {
        if (_explicit)
        {
            var config = await (_configuration??throw new InvalidOperationException("Falta el repositorio de configuracion.")).ReadAsync(cancellationToken);
            var access=CarteraPolicy.Resolve(config,representanteId);
            if(access.Consulta.Count==0)return new(false,[],[],[],[]);
            var explicitGestores=CarteraPolicy.Gestores(config,access.Consulta);
            async Task<List<string>> Clients(string[] codes, bool includeUnassigned = false) =>
                codes.Length == 0 && !includeUnassigned ? [] : await _opersabContext.Clientes.AsNoTracking()
                    .Where(x => x.Estado != "9" && (codes.Contains(x.Gestor!) ||
                        (includeUnassigned && (x.Gestor == null || x.Gestor.Trim() == ""))))
                    .Select(x => x.Cosabcli).Distinct().ToListAsync(cancellationToken);
            var read=access.ConsultaGlobalClientes
                ?await _opersabContext.Clientes.AsNoTracking().Where(x=>x.Estado!="9").Select(x=>x.Cosabcli).Distinct().ToListAsync(cancellationToken)
                :await Clients(explicitGestores);
            var create=await Clients(CarteraPolicy.Gestores(config,access.Crear), access.PuedeCrearSinGestor(representanteId));
            var enter=await Clients(CarteraPolicy.Gestores(config,access.Ingresar));
            return new(true,explicitGestores,read,create,enter,access.ConsultaGlobalClientes);
        }
        var representanteExiste = await _appContext.Representantes
            .AsNoTracking()
            .AnyAsync(
                representante => representante.RepresentanteId == representanteId && representante.Activo,
                cancellationToken);

        if (!representanteExiste)
        {
            return new RepresentanteClientScope(false, [], []);
        }

        // Los cosabcli estan asociados a UserRepresentante mediante CodeRepresentante.
        // Primero localizar esas filas en clientes; su gestor determina la cartera accesible.
        var representativeClientCodes = (await _appContext.CodeRepresentantes
                .AsNoTracking()
                .Where(code => code.RepresentanteId == representanteId)
                .Select(code => code.Cosabcli)
                .Distinct()
                .ToListAsync(cancellationToken))
            .Select(Normalize)
            .Where(code => code.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (representativeClientCodes.Count == 0)
        {
            return new RepresentanteClientScope(true, [], []);
        }

        var gestores = (await _opersabContext.Clientes
                .AsNoTracking()
                .Where(cliente => representativeClientCodes.Contains(cliente.Cosabcli))
                .Where(cliente => cliente.Gestor != null && cliente.Gestor != string.Empty)
                .Select(cliente => cliente.Gestor!)
                .Distinct()
                .ToListAsync(cancellationToken))
            .Select(Normalize)
            .Where(gestor => gestor.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (gestores.Count == 0)
        {
            return new RepresentanteClientScope(true, [], []);
        }

        var clientCodes = (await _opersabContext.Clientes
                .AsNoTracking()
                .Where(cliente =>
                    cliente.Estado != "9" &&
                    cliente.Gestor != null &&
                    gestores.Contains(cliente.Gestor))
                .Select(cliente => cliente.Cosabcli)
                .Distinct()
                .ToListAsync(cancellationToken))
            .Select(Normalize)
            .Where(code => code.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        return new RepresentanteClientScope(true, gestores, clientCodes);
    }

    private static string Normalize(string? value) => value?.Trim() ?? string.Empty;
}
