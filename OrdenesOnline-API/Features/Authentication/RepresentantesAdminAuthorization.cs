using System.IdentityModel.Tokens.Jwt;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using OrdenesOnline.Infrastructure.Persistence;

namespace OrdenesOnline_API.Features.Authentication;

public sealed class RepresentantesAdminRequirement : IAuthorizationRequirement;
public sealed class RepresentantesAdminHandler(AppDbContext db) : AuthorizationHandler<RepresentantesAdminRequirement>
{
    protected override async Task HandleRequirementAsync(AuthorizationHandlerContext context,RepresentantesAdminRequirement requirement)
    {
        if(int.TryParse(context.User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value,out var id)
            && await db.Representantes.AsNoTracking().AnyAsync(x=>x.RepresentanteId==id&&x.Activo&&x.EsAdmin))
            context.Succeed(requirement);
    }
}
