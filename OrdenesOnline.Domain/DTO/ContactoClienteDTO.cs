using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace OrdenesOnline.Domain.DTO;

public sealed record ContactoClienteDTO(
    string Cosabcli, string Nombres, string ApellidoPaterno, string ApellidoMaterno,
    bool EsMancomunado, string Descripcion, IReadOnlyList<string> Correos, string Celular,
    string? PaisCelular, string NumeroNacional, bool PuedeEditar, string Revision,
    string? CelularSugerido, bool CelularHistorico, IReadOnlyList<FirmanteContactoDTO> Firmantes);

public sealed record FirmanteContactoDTO(decimal Item, string TipoApo, string NombreCompleto,
    string Celular, string? PaisCelular, string NumeroNacional, string? CelularSugerido, bool CelularHistorico);

public sealed record PaginaContactosDTO(
    int Pagina, int TamanoPagina, int Total, IReadOnlyList<ContactoClienteDTO> Clientes);

public sealed record PaisTelefonoDTO(string Pais, string Prefijo);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class ActualizarContactoRequest
{
    [Required, StringLength(64, MinimumLength = 64)]
    public string Revision { get; init; } = "";

    [MaxLength(200)]
    public string?[]? Correos { get; init; }

    public EditarCelularRequest? Celular { get; init; }

    public EditarCelularFirmanteRequest?[]? CelularesFirmantes { get; init; }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class EditarCelularFirmanteRequest
{
    public required decimal Item { get; init; }

    [Required, StringLength(2)]
    public string TipoApo { get; init; } = "";

    [Required]
    public EditarCelularRequest? Celular { get; init; }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class EditarCelularRequest
{
    [StringLength(2)]
    public string? Pais { get; init; }

    [Required(AllowEmptyStrings = true), StringLength(40)]
    public string? Numero { get; init; }
}
