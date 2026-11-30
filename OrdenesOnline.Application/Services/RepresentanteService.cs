using OrdenesOnline.Domain.DTO;
using OrdenesOnline.Domain.entities;
using OrdenesOnline.Domain.interfaces;

namespace OrdenesOnline.Application.Services;

public sealed class RepresentanteService
{
    private readonly IRepresentanteRepository _repository;
    private readonly ActionTokenService _actionTokenService;
    private readonly IRepresentantesConfiguracionRepository _configuration;

    public RepresentanteService(
        IRepresentanteRepository repository,
        ActionTokenService actionTokenService,
        IRepresentantesConfiguracionRepository configuration)
    {
        _repository = repository;
        _actionTokenService = actionTokenService;
        _configuration = configuration;
    }

    public Task<IEnumerable<Representante>> GetAll(CancellationToken cancellationToken = default) =>
        _repository.GetAllAsync(cancellationToken);

    public Task<RepresentanteDTO?> GetById(int id, CancellationToken cancellationToken = default) =>
        _repository.GetByIdAsync(id, cancellationToken);

    public Task<Representante?> GetByEmail(string email, CancellationToken cancellationToken = default) =>
        _repository.GetByEmail(email, cancellationToken);

    public Task<PasswordValidationResult?> Login(
        string correoCorporativo,
        string password,
        CancellationToken cancellationToken = default) =>
        _repository.Login(correoCorporativo, password, cancellationToken);

    public Task<(int UserId, IssuedActionToken Token)?> CreatePasswordResetTokenAsync(string email, CancellationToken ct) =>
        _configuration.TransactionAsync<(int, IssuedActionToken)?>(false, async cancellationToken =>
        {
            var user = await _repository.GetByEmail(email, cancellationToken);
            return user is null ? null : (user.RepresentanteId,
                await _actionTokenService.CreatePasswordResetTokenAsync(user.RepresentanteId, cancellationToken));
        }, ct);

    public Task<bool> UpdatePasswordByToken(
        string token,
        string password,
        CancellationToken cancellationToken = default) =>
        _configuration.TransactionAsync(false, ct => ApplyPasswordResetAsync(token, password, ct), cancellationToken);

    private async Task<bool> ApplyPasswordResetAsync(string token, string password, CancellationToken cancellationToken)
    {
        var storedToken = await _actionTokenService.ValidateAsync(
            token,
            ActionTokenService.PasswordResetType,
            cancellationToken);

        if (storedToken is null)
        {
            return false;
        }

        var representante = await _repository.GetByIdAsync(storedToken.UserId, cancellationToken);
        if (representante is null ||
            !await _actionTokenService.TryMarkUsedAsync(storedToken.TokenId, cancellationToken))
        {
            return false;
        }

        return await _repository.UpdatePassword(
            representante.CorreoCorporativo,
            password,
            cancellationToken);
    }
}
