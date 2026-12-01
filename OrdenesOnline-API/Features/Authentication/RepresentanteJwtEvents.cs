using System.IdentityModel.Tokens.Jwt;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using OrdenesOnline.Application.Services;
using OrdenesOnline.Infrastructure.Persistence;

namespace OrdenesOnline_API.Features.Authentication;

public sealed class RepresentanteJwtEvents(AppDbContext db) : JwtBearerEvents
{
    public override async Task TokenValidated(TokenValidatedContext context)
    {
        var principal = context.Principal;
        var email = principal?.FindFirst(JwtRegisteredClaimNames.Email)?.Value;
        if (email is null || !int.TryParse(principal?.FindFirst(JwtRegisteredClaimNames.Sub)?.Value, out var id))
        {
            context.Fail("Identidad autenticada inválida.");
            return;
        }

        var key = id.ToString();
        var account = await db.Representantes.AsNoTracking()
            .Where(user => user.RepresentanteId == id && user.Activo && user.CorreoCorporativo == email)
            .Select(_ => new
            {
                Status = db.AuditoriaRepresentantes.Where(row => row.Entidad == "usuario" && row.Clave == key)
                    .OrderByDescending(row => row.AuditoriaId)
                    .Select(row => new { row.AuditoriaId, row.FechaUtc }).FirstOrDefault()
            })
            .SingleOrDefaultAsync(context.HttpContext.RequestAborted);

        if (account is null)
        {
            context.Fail("La cuenta ya no está activa o su correo ha cambiado.");
            return;
        }

        var revision = principal!.FindFirst(TokenService.RevisionEstadoClaim)?.Value;
        if (revision is not null)
        {
            if (!long.TryParse(revision, out var issuedRevision) || issuedRevision != (account.Status?.AuditoriaId ?? 0))
                context.Fail("La sesión expiró por un cambio en el estado de la cuenta.");
            return;
        }

        // Los tokens anteriores a la revisión de estado solo siguen vigentes si se emitieron después del cambio.
        if (account.Status is not null &&
            (!long.TryParse(principal.FindFirst(JwtRegisteredClaimNames.Iat)?.Value, out var issuedAt) ||
             issuedAt <= EpochTime.GetIntDate(DateTime.SpecifyKind(account.Status.FechaUtc, DateTimeKind.Utc))))
            context.Fail("La sesión expiró por un cambio en el estado de la cuenta.");
    }
}
