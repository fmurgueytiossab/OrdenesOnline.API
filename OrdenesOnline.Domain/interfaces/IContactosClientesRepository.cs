namespace OrdenesOnline.Domain.interfaces;

public sealed record ContactoClienteRegistro(
    string Cosabcli, string Nombres, string ApellidoPaterno, string ApellidoMaterno,
    bool EsMancomunado, string Descripcion, string Emailcli, string Nucel, bool PuedeEditar, string Revision)
{
    public IReadOnlyList<FirmanteContactoRegistro> Firmantes { get; init; } = [];
}

public sealed record FirmanteContactoRegistro(decimal Item, string TipoApo, string NombreCompleto, string Nucel);
public sealed record CambioCelularFirmante(decimal Item, string TipoApo, string Nucel);

public sealed record PaginaContactoClienteRegistro(int Pagina, int Total, IReadOnlyList<ContactoClienteRegistro> Clientes);

public interface IContactosClientesRepository
{
    Task<PaginaContactoClienteRegistro> ListarAsync(int representanteId, string busqueda, int pagina, int tamanoPagina, CancellationToken ct);

    Task<string> LeerCorreoParaEditarAsync(int representanteId, string cosabcli, string revision, CancellationToken ct);

    Task<ContactoClienteRegistro> ActualizarAsync(int representanteId, string cosabcli, string revision,
        string? emailcli, string? nucel, IReadOnlyList<CambioCelularFirmante> celularesFirmantes, CancellationToken ct);
}
