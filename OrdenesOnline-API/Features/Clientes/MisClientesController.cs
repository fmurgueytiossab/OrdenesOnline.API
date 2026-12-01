using System.IdentityModel.Tokens.Jwt;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using OrdenesOnline.Application.Services;
using OrdenesOnline.Domain.DTO;

namespace OrdenesOnline_API.Features.Clientes;

[ApiController]
[Authorize]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Route("api/Cliente/mis-clientes")]
public sealed class MisClientesController(ContactosClientesService service) : ControllerBase
{
    [HttpGet]
    public Task<PaginaContactosDTO> Listar([FromQuery(Name = "q")] string? busqueda, [FromQuery(Name = "page")] int pagina = 1,
        [FromQuery(Name = "pageSize")] int tamanoPagina = ContactosClientesService.TamanoPredeterminado, CancellationToken ct = default) =>
        service.ListarAsync(Actor, busqueda, pagina, tamanoPagina, ct);

    [HttpGet("paises-telefono")]
    public IReadOnlyList<PaisTelefonoDTO> PaisesTelefono() => service.PaisesTelefono;

    [HttpPost("{cosabcli}/contacto")]
    public Task<ContactoClienteDTO> Actualizar(string cosabcli, [FromBody] ActualizarContactoRequest request, CancellationToken ct) =>
        service.ActualizarAsync(Actor, cosabcli, request, ct);

    private int Actor => int.TryParse(User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value, out var id) ? id
        : throw new RepresentantesBusinessException("La identidad autenticada no contiene un usuario válido.", 401);
}
