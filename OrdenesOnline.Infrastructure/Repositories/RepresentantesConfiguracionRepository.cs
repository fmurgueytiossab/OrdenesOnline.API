using System.Data;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using OrdenesOnline.Domain.DTO;
using OrdenesOnline.Domain.entities;
using OrdenesOnline.Domain.interfaces;
using OrdenesOnline.Infrastructure.Persistence;

namespace OrdenesOnline.Infrastructure.Repositories;

public sealed class RepresentantesConfiguracionRepository(AppDbContext db, TimeProvider clock) : IRepresentantesConfiguracionRepository
{
    public async Task<ConfiguracionRepresentantes> ReadAsync(CancellationToken ct)
    {
        if(db.Database.CurrentTransaction is null)
            return await TransactionAsync(false,ReadAsync,ct);
        var c=new ConfiguracionRepresentantes {
            Usuarios=await db.Representantes.AsNoTracking().OrderBy(x=>x.RepresentanteId).Select(x=>new UsuarioRepresentanteInfo(
                x.RepresentanteId,x.Nombre,x.CorreoCorporativo,x.Dni,x.CodigoTrabajador,x.Activo,x.EsAdmin,
                x.EsExterno)).ToListAsync(ct),
            Gestores=await db.RepresentanteGestores.AsNoTracking().OrderBy(x=>x.RepresentanteId).ThenBy(x=>x.CodigoGestor).ToListAsync(ct),
            Grupos=await db.GruposRepresentante.AsNoTracking().OrderBy(x=>x.GrupoId).ToListAsync(ct),
            Miembros=await db.GrupoMiembros.AsNoTracking().OrderBy(x=>x.GrupoId).ThenBy(x=>x.RepresentanteId).ToListAsync(ct),
            Perfiles=await db.PerfilesRenta.AsNoTracking().OrderBy(x=>x.RepresentanteId).ThenBy(x=>x.TipoRenta).ToListAsync(ct),
            Reglas=await db.ReglasResponsable.AsNoTracking().OrderBy(x=>x.ReglaId).ToListAsync(ct),
            Opciones=await db.OpcionesResponsable.AsNoTracking().OrderBy(x=>x.ReglaId).ThenBy(x=>x.ResponsableRepresentanteId).ToListAsync(ct),
            Motivos=await db.MotivosAusencia.AsNoTracking().OrderBy(x=>x.MotivoAusenciaId).ToListAsync(ct),
            Ausencias=await db.AusenciasRepresentante.AsNoTracking().OrderBy(x=>x.AusenciaId).ToListAsync(ct)
        };
        c.Revision=Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(c)));
        return c;
    }
    public async Task<T> TransactionAsync<T>(bool administracion, Func<CancellationToken,Task<T>> action, CancellationToken ct)
    {
        await using var tx=await db.Database.BeginTransactionAsync(IsolationLevel.Serializable,ct);
        // Un cambio administrativo y una confirmacion no pueden intercalarse entre validar y guardar.
        var mode=administracion?"Exclusive":"Shared";
        await db.Database.ExecuteSqlInterpolatedAsync($"DECLARE @r int; EXEC @r=sys.sp_getapplock @Resource=N'OrdenesOnline.Representantes',@LockMode={mode},@LockOwner=N'Transaction',@LockTimeout=10000; IF @r<0 THROW 51103,'La configuracion esta siendo modificada. Vuelva a consultar.',1;",ct);
        try { var result=await action(ct); await tx.CommitAsync(ct); return result; }
        catch { await tx.RollbackAsync(CancellationToken.None); db.ChangeTracker.Clear(); throw; }
    }
    public async Task SaveAsync(int actorId,CambioRepresentante c,CancellationToken ct)
    {
        var before=await ReadAsync(ct);
        object? old=null; object updated; var now=clock.GetUtcNow().UtcDateTime;
        void Stamp(ConfiguracionAuditada row) { row.ModificadoPorId=actorId; row.FechaModificacionUtc=now; }
        switch(c.Tipo)
        {
            case "gestor":
                var rg=await db.RepresentanteGestores.FindAsync([c.RepresentanteId,c.CodigoGestor],ct);
                old=before.Gestores.SingleOrDefault(x=>x.RepresentanteId==c.RepresentanteId&&x.CodigoGestor==c.CodigoGestor);
                if(rg is null){rg=new(){RepresentanteId=c.RepresentanteId,CodigoGestor=c.CodigoGestor};db.Add(rg);}
                rg.Activo=c.Activo;Stamp(rg);updated=rg;break;
            case "grupo":
                var g=c.Id==0?null:await db.GruposRepresentante.FindAsync([c.Id],ct);
                old=before.Grupos.SingleOrDefault(x=>x.GrupoId==c.Id);
                if(g is null){g=new();db.Add(g);} g.Nombre=c.Nombre;g.GrupoPadreId=c.GrupoPadreId;g.Activo=c.Activo;
                if(c.PuedeConsultarTodosClientes.HasValue)g.PuedeConsultarTodosClientes=c.PuedeConsultarTodosClientes.Value;
                Stamp(g);updated=g;break;
            case "miembro":
                var m=await db.GrupoMiembros.FindAsync([c.Id,c.RepresentanteId],ct);
                old=before.Miembros.SingleOrDefault(x=>x.GrupoId==c.Id&&x.RepresentanteId==c.RepresentanteId);
                if(m is null){m=new(){GrupoId=c.Id,RepresentanteId=c.RepresentanteId};db.Add(m);}
                m.Activo=c.Activo;m.IncluyeDescendientes=c.IncluyeDescendientes;Stamp(m);updated=m;break;
            case "perfil":
                var p=await db.PerfilesRenta.FindAsync([c.RepresentanteId,c.TipoRenta],ct);
                old=before.Perfiles.SingleOrDefault(x=>x.RepresentanteId==c.RepresentanteId&&x.TipoRenta==c.TipoRenta);
                if(p is null){p=new(){RepresentanteId=c.RepresentanteId,TipoRenta=c.TipoRenta};db.Add(p);}
                p.EsAsesor=c.EsAsesor;p.EsOperador=c.EsOperador;Stamp(p);updated=p;break;
            case "regla":
                var previous=await db.ReglasResponsable.SingleOrDefaultAsync(x=>x.Activo&&x.TitularRepresentanteId==c.RepresentanteId&&x.TipoRenta==c.TipoRenta&&x.Accion==c.Accion,ct);
                old=before.Reglas.SingleOrDefault(x=>x.ReglaId==previous?.ReglaId);
                if(previous is not null){previous.Activo=false;Stamp(previous);await db.SaveChangesAsync(ct);}
                var r=new ReglaResponsable {TitularRepresentanteId=c.RepresentanteId,TipoRenta=c.TipoRenta,Accion=c.Accion,ModoResolucion=c.ModoResolucion,Activo=c.Activo};Stamp(r);
                db.Add(r);await db.SaveChangesAsync(ct);
                foreach(var id in c.Opciones)db.Add(new ReglaResponsableOpcion{ReglaId=r.ReglaId,ResponsableRepresentanteId=id});updated=r;break;
            case "ausencia":
                var a=c.Id==0?null:await db.AusenciasRepresentante.FindAsync([c.Id],ct);
                old=before.Ausencias.SingleOrDefault(x=>x.AusenciaId==c.Id);
                if(a is null){a=new(){RepresentanteId=c.RepresentanteId,MotivoAusenciaId=c.MotivoAusenciaId,Detalle=c.Detalle,DesdeUtc=c.Desde!.Value.UtcDateTime,HastaUtc=c.Hasta!.Value.UtcDateTime};db.Add(a);}
                else a.Cancelada=true;Stamp(a);updated=a;break;
            case "usuario":
                var u=await db.Representantes.FindAsync([c.RepresentanteId],ct)??throw new RepresentantesBusinessException("Usuario inexistente.",404);
                if (u.Activo == c.Activo) return;
                old=before.Usuarios.Single(x=>x.RepresentanteId==c.RepresentanteId);
                u.Activo=c.Activo;
                // Nunca serializar la entidad UserRepresentante, que contiene Password.
                updated=new {u.RepresentanteId,u.Activo};
                if (!u.Activo) await RevokePasswordResetAsync(u.RepresentanteId, ct);
                break;
            case "alta-usuario":
            case "editar-usuario":
                var user = await SaveIdentityAsync(c, ct);
                old = before.Usuarios.SingleOrDefault(x => x.RepresentanteId == user.RepresentanteId);
                updated = user;
                if (old is UsuarioRepresentanteInfo previousUser && previousUser.CorreoCorporativo != user.CorreoCorporativo)
                    await RevokePasswordResetAsync(user.RepresentanteId, ct);
                if (c.CodigosGestor is not null)
                    await SaveAssignedGestoresAsync(actorId, user.RepresentanteId, c.CodigosGestor, now, ct);
                break;
            default: throw new RepresentantesBusinessException("Operacion administrativa invalida.",400);
        }
        await db.SaveChangesAsync(ct);
        var key=updated switch {
            RepresentanteGestor x=>$"{x.RepresentanteId}:{x.CodigoGestor}", GrupoRepresentante x=>$"{x.GrupoId}",
            GrupoRepresentanteMiembro x=>$"{x.GrupoId}:{x.RepresentanteId}", RepresentantePerfilRenta x=>$"{x.RepresentanteId}:{x.TipoRenta}",
            UsuarioRepresentanteInfo x=>$"{x.RepresentanteId}",
            ReglaResponsable x=>$"{x.ReglaId}", RepresentanteAusencia x=>$"{x.AusenciaId}", _=>$"{c.RepresentanteId}"};
        db.AuditoriaRepresentantes.Add(new(){ActorRepresentanteId=actorId,Entidad=c.Tipo,Clave=key,
            AntesJson=old is null?null:JsonSerializer.Serialize(old),DespuesJson=JsonSerializer.Serialize(new {Registro=updated,Solicitud=c}),FechaUtc=now});
        await db.SaveChangesAsync(ct);
    }

    private async Task<UsuarioRepresentanteInfo> SaveIdentityAsync(CambioRepresentante change, CancellationToken ct)
    {
        Representante row;
        if (change.Tipo == "alta-usuario")
        {
            row = new Representante { Password = await EncryptInitialPasswordAsync(ct) };
            db.Representantes.Add(row);
        }
        else
        {
            row = await db.Representantes.FindAsync([change.RepresentanteId], ct)
                ?? throw new RepresentantesBusinessException("Representante inexistente.", 404);
        }

        row.Nombre = change.Nombre;
        row.CorreoCorporativo = change.CorreoCorporativo!;
        row.Dni = change.Dni!;
        row.CodigoTrabajador = change.CodigoTrabajador;
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException is SqlException { Number: 2601 or 2627 })
        {
            throw new RepresentantesBusinessException("El correo corporativo, DNI o código de trabajador ya está registrado.");
        }

        return new(row.RepresentanteId, row.Nombre, row.CorreoCorporativo, row.Dni, row.CodigoTrabajador,
            row.Activo, row.EsAdmin, row.EsExterno);
    }

    private async Task SaveAssignedGestoresAsync(int actorId, int representanteId, string[] codigos, DateTime now, CancellationToken ct)
    {
        var rows = await db.RepresentanteGestores.Where(g => g.RepresentanteId == representanteId).ToListAsync(ct);
        var comparer = StringComparer.OrdinalIgnoreCase;
        var previous = rows.Where(g => g.Activo).Select(g => g.CodigoGestor.Trim()).ToHashSet(comparer);
        var selected = codigos.ToHashSet(comparer);
        if (previous.SetEquals(selected)) return;

        foreach (var row in rows)
        {
            var active = selected.Contains(row.CodigoGestor.Trim());
            if (row.Activo == active) continue;
            row.Activo = active;
            row.ModificadoPorId = actorId;
            row.FechaModificacionUtc = now;
        }

        foreach (var code in selected.Except(rows.Select(g => g.CodigoGestor.Trim()), comparer))
        {
            db.RepresentanteGestores.Add(new()
            {
                RepresentanteId = representanteId, CodigoGestor = code, Activo = true,
                ModificadoPorId = actorId, FechaModificacionUtc = now
            });
        }

        db.AuditoriaRepresentantes.Add(new()
        {
            ActorRepresentanteId = actorId, Entidad = "gestores-usuario", Clave = representanteId.ToString(), FechaUtc = now,
            AntesJson = JsonSerializer.Serialize(previous.Order(comparer)),
            DespuesJson = JsonSerializer.Serialize(selected.Order(comparer))
        });
    }

    private async Task<byte[]> EncryptInitialPasswordAsync(CancellationToken ct)
    {
        await using var command = db.Database.GetDbConnection().CreateCommand();
        command.Transaction = db.Database.CurrentTransaction!.GetDbTransaction();
        command.CommandType = CommandType.StoredProcedure;
        command.CommandText = "dbo.usp_EncryptText";
        command.Parameters.Add(new SqlParameter("@TextToEncrypt", SqlDbType.NVarChar, -1)
        {
            Value = Convert.ToHexString(RandomNumberGenerator.GetBytes(32))
        });
        var encrypted = new SqlParameter("@EncryptedText", SqlDbType.VarBinary, -1) { Direction = ParameterDirection.Output };
        command.Parameters.Add(encrypted);
        await command.ExecuteNonQueryAsync(ct);
        return encrypted.Value as byte[] ?? throw new InvalidOperationException("No se pudo cifrar la contraseña inicial.");
    }

    private Task RevokePasswordResetAsync(int id, CancellationToken ct) => db.ActionTokens
        .Where(token => token.UserId == id && token.Type == ActionTokenTypes.PasswordReset && !token.IsUsed && !token.IsRevoked)
        .ExecuteUpdateAsync(setters => setters.SetProperty(token => token.IsRevoked, true), ct);

    public async Task<IReadOnlyList<RepresentanteConfiguracionAuditoria>> AuditAsync(CancellationToken ct)=>
        await db.AuditoriaRepresentantes.AsNoTracking().OrderByDescending(x=>x.AuditoriaId).Take(200).ToListAsync(ct);
}
