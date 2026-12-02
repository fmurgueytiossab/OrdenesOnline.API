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
    public Task EditaLaListaDeGestoresYConservaElHistorialDeAsignacion() =>
        RepresentantesPersistenceTests.WithDatabase(async connection =>
        {
            await Execute(connection, await DatabaseTestScripts.ReadCreate());
            await Execute(connection, """
                INSERT dbo.UserRepresentante(Nombre,Dni,Correo_Corporativo,Password,EsAdmin)
                VALUES('Admin','10000001','admin@example.test',0x01,1),('Operador','10000002','operador@example.test',0x02,0);
                INSERT dbo.RepresentanteGestor(RepresentanteId,CodigoGestor,ModificadoPorId) VALUES (2,'000002',1);
                """);
            await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlServer(connection.ConnectionString).Options);
            var store = new RepresentantesConfiguracionRepository(db, TimeProvider.System);
            var catalog = new RepresentantesConfiguracionTests.OpersabFake
            {
                Gestores = [new("000002", "Primero"), new("000003", "Segundo"), new("000004", "Tercero")]
            };
            var service = new RepresentantesConfiguracionService(store, catalog, new PropuestaRepository(db),
                new ConfigurationBuilder().Build(), TimeProvider.System);
            var admin = Controller(service, 1);
            var view = await admin.Listar(default);
            Assert.Equal(["000002"], view.Representantes.Single(x => x.RepresentanteId == 2).CodigosGestor);
            var request = new GuardarRepresentanteRequest
            {
                Revision = view.Revision, Nombre = "Operador", CorreoCorporativo = "operador@example.test",
                Dni = "10000002", CodigosGestor = ["000004", " 000003 ", "000003"]
            };
            Assert.Equal(403, (await Assert.ThrowsAsync<RepresentantesBusinessException>(() =>
                Controller(service, 2).Editar(2, request, default))).StatusCode);
            var updated = await admin.Editar(2, request, default);
            Assert.Equal(["000003", "000004"], updated.Representantes.Single(x => x.RepresentanteId == 2).CodigosGestor);
            Assert.False((await db.RepresentanteGestores.FindAsync([2, "000002"]))!.Activo);
            Assert.Equal(409, (await Assert.ThrowsAsync<RepresentantesBusinessException>(() => admin.Editar(2, request, default))).StatusCode);

            request.Revision = updated.Revision;
            request.Nombre = "No se guarda si el código es inválido";
            request.CodigosGestor = ["999999"];
            Assert.Equal(400, (await Assert.ThrowsAsync<RepresentantesBusinessException>(() => admin.Editar(2, request, default))).StatusCode);
            Assert.Equal(updated.Revision, (await admin.Listar(default)).Revision);

            request.Nombre = "Operador editado";
            request.CodigosGestor = null;
            var preserved = await admin.Editar(2, request, default);
            Assert.Equal(["000003", "000004"], preserved.Representantes.Single(x => x.RepresentanteId == 2).CodigosGestor);
            request.Revision = preserved.Revision;
            request.CodigosGestor = ["000002"];
            var restored = await admin.Editar(2, request, default);
            Assert.Equal(["000002"], restored.Representantes.Single(x => x.RepresentanteId == 2).CodigosGestor);
            Assert.Equal(3, await db.RepresentanteGestores.CountAsync(x => x.RepresentanteId == 2));
            Assert.Equal(2, (await store.AuditAsync(default)).Count(x => x.Entidad == "gestores-usuario" && x.Clave == "2"));
        });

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
            Assert.False(await representativeService.UpdatePasswordByToken(firstReset.Value, password));
            Assert.Equal(1, (await representatives.Login(row.CorreoCorporativo, password))?.IsValid);
            Assert.Equal(0, (await representatives.Login(row.CorreoCorporativo, "clave incorrecta"))?.IsValid);
            Assert.Null(await representatives.Login("sin-cuenta@example.test", password));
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

            await using var accessCommand = new SqlCommand("""
                SELECT RepresentanteId,Evento,Exitoso,FechaUtc
                FROM dbo.RepresentanteAccesoAuditoria ORDER BY EventoId;
                """, connection);
            await using var events = await accessCommand.ExecuteReaderAsync();
            var access = new List<(int? RepresentativeId, string Event, bool Success)>();
            while (await events.ReadAsync())
            {
                Assert.False(events.IsDBNull(3));
                access.Add((events.IsDBNull(0) ? null : events.GetInt32(0), events.GetString(1), events.GetBoolean(2)));
            }
            Assert.Equal([
                (row.RepresentanteId, "recuperacion_completada", true),
                (row.RepresentanteId, "login", true),
                (row.RepresentanteId, "login", false),
                (null, "login", false),
                (row.RepresentanteId, "login", true),
                (row.RepresentanteId, "recuperacion_completada", true),
                (row.RepresentanteId, "login", true),
                (row.RepresentanteId, "login", false),
                (row.RepresentanteId, "login", true)
            ], access);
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
