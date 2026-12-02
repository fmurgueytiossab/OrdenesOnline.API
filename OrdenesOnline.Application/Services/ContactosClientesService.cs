using System.Net.Mail;
using Microsoft.Extensions.Logging;
using OrdenesOnline.Domain.DTO;
using OrdenesOnline.Domain.entities;
using OrdenesOnline.Domain.interfaces;

namespace OrdenesOnline.Application.Services;

public sealed class ContactosClientesService(IContactosClientesRepository repository, ILogger<ContactosClientesService> logger,
    IVerificadorDominioCorreo verificador)
{
    public const int TamanoPredeterminado = 5;

    public IReadOnlyList<PaisTelefonoDTO> PaisesTelefono => TelefonoContacto.Catalogo;

    public async Task<PaginaContactosDTO> ListarAsync(int representanteId, string? busqueda, int pagina, int tamanoPagina,
        CancellationToken ct)
    {
        var search = busqueda?.Trim() ?? "";
        if (search.Length > 100 || pagina < 1 || tamanoPagina is < 1 or > 50)
            throw new RepresentantesBusinessException("Ingrese una búsqueda de hasta 100 caracteres, una página válida y entre 1 y 50 filas.", 400);

        var result = await repository.ListarAsync(representanteId, search, pagina, tamanoPagina, ct);
        return new(result.Pagina, tamanoPagina, result.Total, result.Clientes.Select(Project).ToArray());
    }

    public async Task<ContactoClienteDTO> ActualizarAsync(int representanteId, string codigo, ActualizarContactoRequest request,
        CancellationToken ct)
    {
        var cosabcli = codigo.Trim();
        if (cosabcli.Length is < 1 or > 6)
            throw new RepresentantesBusinessException("El código de cliente no es válido.", 400);
        var celularesFirmantes = NormalizarFirmantes(request.CelularesFirmantes ?? []);
        if (request.Correos is null && request.Celular is null && celularesFirmantes.Count == 0)
            throw new RepresentantesBusinessException("Indique los datos de contacto que desea actualizar.", 400);

        var celular = request.Celular is null ? null : TelefonoContacto.Normalizar(request.Celular);
        string? emails = null;
        if (request.Correos is not null)
        {
            var vigente = await repository.LeerCorreoParaEditarAsync(representanteId, cosabcli, request.Revision, ct);
            emails = await NormalizarCorreosAsync(request.Correos, vigente, ct);
        }
        var result = await repository.ActualizarAsync(representanteId, cosabcli, request.Revision, emails, celular, celularesFirmantes, ct);
        logger.LogInformation("Contacto de cliente {Cosabcli} guardado por representante {RepresentanteId}. Editó correos {EditoCorreos}, editó celular principal {EditoCelular}, celulares de firmantes enviados {CantidadFirmantes}.",
            cosabcli, representanteId, emails is not null, celular is not null, celularesFirmantes.Count);
        return Project(result);
    }

    private static IReadOnlyList<CambioCelularFirmante> NormalizarFirmantes(EditarCelularFirmanteRequest?[] cambios)
    {
        var celulares = new List<CambioCelularFirmante>(cambios.Length);
        var claves = new HashSet<(decimal Item, string TipoApo)>();
        foreach (var cambio in cambios)
        {
            if (cambio?.Celular is null || string.IsNullOrWhiteSpace(cambio.TipoApo))
                throw new RepresentantesBusinessException("Identifique el firmante y su celular.", 400);
            var tipo = cambio.TipoApo.Trim();
            if (!claves.Add((cambio.Item, tipo)))
                throw new RepresentantesBusinessException("Envíe un solo cambio por firmante.", 400);
            celulares.Add(new(cambio.Item, tipo, TelefonoContacto.Normalizar(cambio.Celular)));
        }
        return celulares;
    }

    private async Task<string> NormalizarCorreosAsync(string?[] values, string vigente, CancellationToken ct)
    {
        var existentes = ClienteSearchResult.ParseEmails(vigente).ToHashSet(StringComparer.Ordinal);
        var emails = new List<string>(values.Length);
        var dominios = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var value in values)
        {
            var email = value?.Trim();
            if (email is not null && existentes.Contains(email))
            {
                emails.Add(email);
                continue;
            }
            if (email is null || email.Length > 254 || email.Any(c => !char.IsAscii(c) || char.IsWhiteSpace(c) || char.IsControl(c) || c is ';' or ',') ||
                !MailAddress.TryCreate(email, out var parsed) || parsed.Address != email || !parsed.Host.Contains('.') ||
                parsed.Host.EndsWith('.') || Uri.CheckHostName(parsed.Host) != UriHostNameType.Dns)
                throw new RepresentantesBusinessException("Ingrese una dirección de correo válida en cada campo.", 400);

            emails.Add(email);
            dominios.Add(parsed.Host);
        }

        var joined = string.Join(';', emails.Distinct(StringComparer.OrdinalIgnoreCase));
        if (joined.Length > 400)
            throw new RepresentantesBusinessException("Los correos juntos superan los 400 caracteres que admite OPERSAB.", 400);

        await Task.WhenAll(dominios.Select(async dominio =>
        {
            if (!await verificador.TieneRutaDeCorreoAsync(dominio, ct))
                throw new RepresentantesBusinessException($"El dominio {dominio} no tiene una ruta de correo válida.", 400);
        }));
        return joined;
    }

    private static ContactoClienteDTO Project(ContactoClienteRegistro x)
    {
        var celular = x.Nucel.Trim();
        var (pais, numero, sugerido, historico) = TelefonoContacto.ParaEdicion(celular);
        return new(x.Cosabcli, x.Nombres, x.ApellidoPaterno, x.ApellidoMaterno, x.EsMancomunado, x.Descripcion,
            ClienteSearchResult.ParseEmails(x.Emailcli), celular, pais, numero, x.PuedeEditar, x.Revision, sugerido, historico,
            x.Firmantes.Select(Project).ToArray());
    }

    private static FirmanteContactoDTO Project(FirmanteContactoRegistro x)
    {
        var celular = x.Nucel.Trim();
        var (pais, numero, sugerido, historico) = TelefonoContacto.ParaEdicion(celular);
        return new(x.Item, x.TipoApo, x.NombreCompleto, celular, pais, numero, sugerido, historico);
    }
}
