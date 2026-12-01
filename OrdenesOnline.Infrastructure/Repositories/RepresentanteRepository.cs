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
                DECLARE @id int, @encrypted varbinary(max), @decrypted nvarchar(max), @revisionEstado bigint;
                SELECT @id = u.RepresentanteId, @encrypted = u.[Password], @revisionEstado = COALESCE(a.AuditoriaId, 0)
                FROM dbo.UserRepresentante u WITH (HOLDLOCK)
                OUTER APPLY (
                    SELECT TOP (1) AuditoriaId FROM dbo.RepresentanteConfiguracionAuditoria
                    WHERE Entidad = 'usuario' AND Clave = CONVERT(varchar(80), u.RepresentanteId)
                    ORDER BY AuditoriaId DESC
                ) a
                WHERE u.Correo_Corporativo = {correo} AND u.Activo = 1;
                IF @id IS NOT NULL
                    EXEC dbo.usp_DecryptText @encrypted, @decrypted OUTPUT;
                SELECT CASE WHEN @decrypted = {password} THEN 1 ELSE 0 END AS IsValid, @id AS RepresentanteId,
                    @revisionEstado AS RevisionEstado
                WHERE @id IS NOT NULL;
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
        var rowsAffected = await _context.Database.ExecuteSqlInterpolatedAsync($"""
            DECLARE @encrypted varbinary(max);
            EXEC dbo.usp_EncryptText {password}, @encrypted OUTPUT;
            IF @encrypted IS NULL THROW 51106, 'No se pudo cifrar la contraseña.', 1;
            UPDATE dbo.UserRepresentante SET [Password] = @encrypted
            WHERE Correo_Corporativo = {correo} AND Activo = 1;
            """,
            cancellationToken);

        return rowsAffected > 0;
    }

    public Task<Representante?> GetByEmail(string email, CancellationToken cancellationToken = default) =>
        _context.Representantes
            .AsNoTracking()
            .FirstOrDefaultAsync(user => user.Activo && user.CorreoCorporativo == email, cancellationToken);
}
