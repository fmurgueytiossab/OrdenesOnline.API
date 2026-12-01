using System.Net.Sockets;
using DnsClient;
using OrdenesOnline.Domain.DTO;

namespace OrdenesOnline.Application.Services;

public interface IVerificadorDominioCorreo
{
    Task<bool> TieneRutaDeCorreoAsync(string dominio, CancellationToken ct);
}

public sealed class VerificadorDominioCorreo : IVerificadorDominioCorreo
{
    private readonly Lazy<LookupClient> _dns = new(() => new LookupClient(new LookupClientOptions
    {
        Timeout = TimeSpan.FromSeconds(2), Retries = 0, ThrowDnsErrors = false
    }));

    public async Task<bool> TieneRutaDeCorreoAsync(string dominio, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(5));
        var host = dominio + ".";
        try
        {
            var mx = await QueryAsync(host, QueryType.MX, timeout.Token);
            if (mx.Header.ResponseCode == DnsHeaderResponseCode.NotExistentDomain) return false;
            var records = mx.Answers.MxRecords().ToArray();
            if (records.Length != 0) return records.Any(record => record.Exchange.Value.TrimEnd('.').Length != 0);

            // SMTP usa un MX implícito si el dominio tiene dirección pero no publica MX.
            var a = await QueryAsync(host, QueryType.A, timeout.Token);
            if (a.Answers.ARecords().Any()) return true;
            var aaaa = await QueryAsync(host, QueryType.AAAA, timeout.Token);
            return aaaa.Answers.AaaaRecords().Any();
        }
        catch (Exception ex) when (!ct.IsCancellationRequested &&
            ex is DnsResponseException or TimeoutException or SocketException or OperationCanceledException)
        {
            throw new RepresentantesBusinessException("No se pudo verificar el dominio del correo. Intente nuevamente.", 503);
        }
    }

    private async Task<IDnsQueryResponse> QueryAsync(string host, QueryType type, CancellationToken ct)
    {
        var result = await _dns.Value.QueryAsync(host, type, cancellationToken: ct);
        if (result.HasError && result.Header.ResponseCode != DnsHeaderResponseCode.NotExistentDomain)
            throw new RepresentantesBusinessException("No se pudo verificar el dominio del correo. Intente nuevamente.", 503);
        return result;
    }
}
