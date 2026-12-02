using System.Data;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using OrdenesOnline.Domain.DTO;
using OrdenesOnline.Domain.entities;
using OrdenesOnline.Domain.interfaces;
using OrdenesOnline.Infrastructure.Persistence;

namespace OrdenesOnline.Infrastructure.Repositories;

public sealed class RepresentanteRepository : IRepresentanteRepository
{
    private readonly AppDbContext _context;

    public RepresentanteRepository(AppDbContext context)
    {
        _context = context;
    }

    public async Task<IEnumerable<Representante>> GetAllAsync(CancellationToken cancellationToken = default) =>
        await _context.Representantes.AsNoTracking().ToListAsync(cancellationToken);

    public async Task AddAsync(Representante representante, CancellationToken cancellationToken = default)
    {
        await _context.Representantes.AddAsync(representante, cancellationToken);
        await _context.SaveChangesAsync(cancellationToken);
    }

    public async Task UpdateAsync(Representante representante, CancellationToken cancellationToken = default)
    {
        _context.Representantes.Update(representante);
        await _context.SaveChangesAsync(cancellationToken);
    }

    public async Task DeleteAsync(int id, CancellationToken cancellationToken = default)
    {
        var entity = await _context.Representantes.FindAsync([id], cancellationToken);
        if (entity is null)
        {
            return;
        }

        _context.Representantes.Remove(entity);
        await _context.SaveChangesAsync(cancellationToken);
    }

    public async Task<RepresentanteDTO?> GetByIdAsync(
        int representanteId,
        CancellationToken cancellationToken = default)
    {
        var user = await _context.Representantes
            .AsNoTracking()
            .Where(user => user.RepresentanteId == representanteId && user.Activo)
            .Select(user => new RepresentanteDTO
            {
                RepresentanteId = user.RepresentanteId,
                Nombre = user.Nombre,
                CorreoCorporativo = user.CorreoCorporativo,
                Dni = user.Dni,
                Activo = user.Activo,
                EsAdmin = user.EsAdmin,
            })
            .FirstOrDefaultAsync(cancellationToken);

        if (user is null)
        {
            return null;
        }

        user.Cosabcli = await _context.CodeRepresentantes
            .AsNoTracking()
            .Where(code => code.RepresentanteId == representanteId)
            .Select(code => code.Cosabcli)
            .ToListAsync(cancellationToken);

        return user;
    }

    public async Task<PasswordValidationResult?> Login(
        string correo,
        string password,
        CancellationToken cancellationToken = default)
    {
        // Los procedimientos de cuenta heredados limitan el correo a 50 caracteres y la clave descifrada a 20.
        var results = await _context.Set<PasswordValidationResult>()
            .FromSqlInterpolated($"""
                DECLARE @id int, @activa bit, @encrypted varbinary(max), @decrypted nvarchar(max), @revisionEstado bigint;
                SELECT @id = u.RepresentanteId, @activa = u.Activo, @encrypted = u.[Password],
                    @revisionEstado = COALESCE(a.AuditoriaId, 0)
                FROM dbo.UserRepresentante u WITH (HOLDLOCK)
                OUTER APPLY (
                    SELECT TOP (1) AuditoriaId FROM dbo.RepresentanteConfiguracionAuditoria
                    WHERE Entidad = 'usuario' AND Clave = CONVERT(varchar(80), u.RepresentanteId)
                    ORDER BY AuditoriaId DESC
                ) a
                WHERE u.Correo_Corporativo = {correo};
                IF @activa = 1
                    EXEC dbo.usp_DecryptText @encrypted, @decrypted OUTPUT;
                DECLARE @valido int = CASE WHEN @decrypted = {password} THEN 1 ELSE 0 END;
                INSERT dbo.RepresentanteAccesoAuditoria(RepresentanteId,Evento,Exitoso)
                VALUES(@id,'login',@valido);
                SELECT @valido AS IsValid, @id AS RepresentanteId,
                    @revisionEstado AS RevisionEstado
                WHERE @activa = 1;
                """)
            .AsNoTracking()
            .ToListAsync(cancellationToken);

        return results.FirstOrDefault();
    }

    public async Task<bool> UpdatePassword(
        string correo,
        string password,
        CancellationToken cancellationToken = default)
    {
        // En el flujo de recuperación se reutiliza la transacción que consume el token.
        await using var transaction = _context.Database.CurrentTransaction is null
            ? await _context.Database.BeginTransactionAsync(cancellationToken) : null;
        var actualizado = new SqlParameter("@actualizado", SqlDbType.Bit) { Direction = ParameterDirection.Output };
        await _context.Database.ExecuteSqlInterpolatedAsync($"""
            DECLARE @encrypted varbinary(max);
            DECLARE @actualizados TABLE(RepresentanteId int NOT NULL);
            EXEC dbo.usp_EncryptText {password}, @encrypted OUTPUT;
            IF @encrypted IS NULL THROW 51106, 'No se pudo cifrar la contraseña.', 1;
            UPDATE dbo.UserRepresentante SET [Password] = @encrypted
            OUTPUT inserted.RepresentanteId INTO @actualizados
            WHERE Correo_Corporativo = {correo} AND Activo = 1;
            INSERT dbo.RepresentanteAccesoAuditoria(RepresentanteId,Evento,Exitoso)
            SELECT RepresentanteId,'recuperacion_completada',1 FROM @actualizados;
            SET {actualizado} = CASE WHEN EXISTS(SELECT 1 FROM @actualizados) THEN 1 ELSE 0 END;
            """,
            cancellationToken);
        if (transaction is not null) await transaction.CommitAsync(cancellationToken);
        return actualizado.Value is true;
    }

    public Task<Representante?> GetByEmail(string email, CancellationToken cancellationToken = default) =>
        _context.Representantes
            .AsNoTracking()
            .FirstOrDefaultAsync(user => user.Activo && user.CorreoCorporativo == email, cancellationToken);
}
