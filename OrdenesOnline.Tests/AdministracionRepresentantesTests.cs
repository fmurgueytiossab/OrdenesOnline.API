using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using OrdenesOnline.Application.Services;
using OrdenesOnline.Domain.DTO;
using OrdenesOnline.Infrastructure.Persistence;
using OrdenesOnline.Infrastructure.Repositories;
using OrdenesOnline.Tests.TestDoubles;
using OrdenesOnline_API.Features.Authentication;

namespace OrdenesOnline.Tests;

public sealed class AdministracionRepresentantesTests
{
    [LocalDbFact]
    public Task AltaEdicionBajaYReactivacionConservanIdentidadYControlanElAcceso() =>
        RepresentantesPersistenceTests.WithDatabase(async connection =>
        {
            await Execute(connection, await DatabaseTestScripts.ReadCreate());
            await Execute(connection, $"""
                CREATE MASTER KEY ENCRYPTION BY PASSWORD='{Guid.NewGuid():N}';
                CREATE CERTIFICATE DATAWEB_CERTIFICATE WITH SUBJECT='Prueba local';
                CREATE SYMMETRIC KEY DATAWEB_KEY WITH ALGORITHM=AES_256 ENCRYPTION BY CERTIFICATE DATAWEB_CERTIFICATE;
                INSERT dbo.UserRepresentante(Nombre,Dni,Correo_Corporativo,Password,EsAdmin)
                VALUES('Admin','10000001','admin@example.test',0x01,1),('Operador','10000002','operador@example.test',0x02,0);
                """);
            await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlServer(connection.ConnectionString).Options);
            var settings = new ConfigurationBuilder().Build();
            var store = new RepresentantesConfiguracionRepository(db, TimeProvider.System);
            var configuration = new RepresentantesConfiguracionService(store, new RepresentantesConfiguracionTests.OpersabFake(),
                new PropuestaRepository(db), settings, TimeProvider.System);
            var admin = Controller(configuration, 1);
            var operatorController = Controller(configuration, 2);
            var initial = await admin.Listar(default);
            var request = new GuardarRepresentanteRequest
            {
                Revision = initial.Revision, Nombre = " Persona nueva ", CorreoCorporativo = "nueva@example.test",
                Dni = "01000003", CodigoTrabajador = "0003"
            };
            Assert.Equal(403, (await Assert.ThrowsAsync<RepresentantesBusinessException>(() => operatorController.Crear(request, default))).StatusCode);
            var created = await admin.Crear(request, default);
            var row = created.Representantes.Single(u => u.Dni == "01000003");
            Assert.Equal("Persona nueva", row.Nombre);
            Assert.True(row.Activo);
            Assert.False(row.EsAdmin);
            Assert.DoesNotContain("Password", JsonSerializer.Serialize(created));
            Assert.Equal(409, (await Assert.ThrowsAsync<RepresentantesBusinessException>(() => admin.Crear(request, default))).StatusCode);
            request.Revision = created.Revision;
            Assert.Equal("El correo corporativo ya está registrado.",
                (await Assert.ThrowsAsync<RepresentantesBusinessException>(() => admin.Crear(request, default))).Message);

            var representatives = new RepresentanteRepository(db);
            var tokens = new ActionTokenService(new ActionTokenRepository(db), settings);
            var representativeService = new RepresentanteService(representatives, tokens, store);
            var firstReset = (await representativeService.CreatePasswordResetTokenAsync(row.CorreoCorporativo, default))!.Value.Token;
            const string password = "Initial-Password-For-Test";
            Assert.True(await representativeService.UpdatePasswordByToken(firstReset.Value, password));
            Assert.Equal(1, (await representatives.Login(row.CorreoCorporativo, password))?.IsValid);
            var pendingReset = await tokens.CreatePasswordResetTokenAsync(row.RepresentanteId);

            request.Nombre = "Nombre actualizado";
            request.CorreoCorporativo = "representante.actualizado.con.correo.largo@example.test";
            var updated = await admin.Editar(row.RepresentanteId, request, default);
            Assert.Equal("Nombre actualizado", updated.Representantes.Single(u => u.RepresentanteId == row.RepresentanteId).Nombre);
            Assert.Null(await tokens.ValidateAsync(pendingReset.Value, ActionTokenService.PasswordResetType));
            Assert.Null(await representativeService.CreatePasswordResetTokenAsync(row.CorreoCorporativo, default));
            Assert.Equal(1, (await representatives.Login(request.CorreoCorporativo, password))?.IsValid);
            var updatedReset = (await representativeService.CreatePasswordResetTokenAsync(request.CorreoCorporativo, default))!.Value.Token;
            const string updatedPassword = "Updated-Long-Password-For-Test";
            Assert.True(await representativeService.UpdatePasswordByToken(updatedReset.Value, updatedPassword));
            var previousLogin = Assert.IsType<PasswordValidationResult>(await representatives.Login(request.CorreoCorporativo, updatedPassword));
            Assert.Equal(1, previousLogin.IsValid);
            Assert.Null((await ValidateSession(db, row.RepresentanteId, request.CorreoCorporativo, previousLogin.RevisionEstado)).Result);

            var confirmation = new RevisionRepresentantesRequest { Revision = updated.Revision };
            Assert.Equal(400, (await Assert.ThrowsAsync<RepresentantesBusinessException>(() => admin.DarDeBaja(1, confirmation, default))).StatusCode);
            var lastReset = await tokens.CreatePasswordResetTokenAsync(row.RepresentanteId);
            db.CodeRepresentantes.Add(new() { RepresentanteId = row.RepresentanteId, Cosabcli = "000123" });
            await db.SaveChangesAsync();
            var inactive = await admin.DarDeBaja(row.RepresentanteId, confirmation, default);
            Assert.False(inactive.Representantes.Single(u => u.RepresentanteId == row.RepresentanteId).Activo);
            Assert.Null(await representatives.Login(request.CorreoCorporativo, updatedPassword));
            Assert.NotNull((await ValidateSession(db, row.RepresentanteId, request.CorreoCorporativo, previousLogin.RevisionEstado)).Result?.Failure);
            Assert.Null(await representatives.GetByEmail(request.CorreoCorporativo));
            Assert.Null(await representativeService.CreatePasswordResetTokenAsync(request.CorreoCorporativo, default));
            Assert.Null(await tokens.ValidateAsync(lastReset.Value, ActionTokenService.PasswordResetType));
            Assert.Equal(409, (await Assert.ThrowsAsync<RepresentantesBusinessException>(() =>
                admin.Reactivar(row.RepresentanteId, confirmation, default))).StatusCode);
            confirmation.Revision = inactive.Revision;
            Assert.Equal(403, (await Assert.ThrowsAsync<RepresentantesBusinessException>(() =>
                operatorController.Reactivar(row.RepresentanteId, confirmation, default))).StatusCode);
            var active = await admin.Reactivar(row.RepresentanteId, confirmation, default);
            Assert.True(active.Representantes.Single(u => u.RepresentanteId == row.RepresentanteId).Activo);
            var newLogin = Assert.IsType<PasswordValidationResult>(await representatives.Login(request.CorreoCorporativo, updatedPassword));
            Assert.Equal(1, newLogin.IsValid);
            Assert.NotEqual(previousLogin.RevisionEstado, newLogin.RevisionEstado);
            Assert.NotNull((await ValidateSession(db, row.RepresentanteId, request.CorreoCorporativo, previousLogin.RevisionEstado)).Result?.Failure);
            Assert.NotNull((await ValidateSession(db, row.RepresentanteId, request.CorreoCorporativo, null)).Result?.Failure);
            Assert.Null((await ValidateSession(db, row.RepresentanteId, request.CorreoCorporativo, newLogin.RevisionEstado)).Result);
            Assert.Null(await tokens.ValidateAsync(lastReset.Value, ActionTokenService.PasswordResetType));

            confirmation.Revision = active.Revision;
            await admin.Reactivar(row.RepresentanteId, confirmation, default);
            Assert.Null((await ValidateSession(db, row.RepresentanteId, request.CorreoCorporativo, newLogin.RevisionEstado)).Result);
            Assert.True(await db.CodeRepresentantes.AnyAsync(x => x.RepresentanteId == row.RepresentanteId));
            var audit = await store.AuditAsync(default);
            Assert.Equal(4, audit.Count);
            Assert.Equal(newLogin.RevisionEstado, audit[0].AuditoriaId);
            Assert.All(audit, entry =>
            {
                Assert.Equal(row.RepresentanteId.ToString(), entry.Clave);
                Assert.DoesNotContain("Password", entry.AntesJson ?? "");
                Assert.DoesNotContain("Password", entry.DespuesJson);
            });
        });

    private static async Task<TokenValidatedContext> ValidateSession(AppDbContext db, int id, string email, long? revision)
    {
        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, id.ToString()),
            new(JwtRegisteredClaimNames.Email, email),
            new(JwtRegisteredClaimNames.Iat, "0")
        };
        if (revision.HasValue) claims.Add(new(TokenService.RevisionEstadoClaim, revision.Value.ToString()));
        var context = new TokenValidatedContext(new DefaultHttpContext(),
            new AuthenticationScheme("Bearer", null, typeof(JwtBearerHandler)), new JwtBearerOptions())
        {
            Principal = new ClaimsPrincipal(new ClaimsIdentity(claims, "Bearer"))
        };
        await new RepresentanteJwtEvents(db).TokenValidated(context);
        return context;
    }

    private static AdministracionRepresentantesController Controller(RepresentantesConfiguracionService service, int actor) =>
        new(service)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(JwtRegisteredClaimNames.Sub, actor.ToString())], "test"))
                }
            }
        };

    private static async Task Execute(SqlConnection connection, string sql)
    {
        await using var command = new SqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }
}
