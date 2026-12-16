using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Xml.Linq;
using Ipv6Watchdog.Core.Models;

namespace Ipv6Watchdog.Core.Services;

/// <summary>
/// Cliente HTTP para modems Huawei HiLink (ex: E8372) com autenticação password_type=4.
/// </summary>
public sealed class HuaweiModemClient
{
    public async Task<(bool Success, string Message)> RebootModemAsync(WatchdogConfig config, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(config.ModemBaseUrl))
            return (false, "URL do modem não configurada.");

        if (string.IsNullOrWhiteSpace(config.ModemPassword))
            return (false, "Senha do modem não configurada.");

        var baseUri = new Uri(config.ModemBaseUrl.TrimEnd('/') + "/");
        var cookieContainer = new CookieContainer();
        using var handler = new HttpClientHandler
        {
            CookieContainer = cookieContainer,
            UseCookies = true
        };
        using var client = new HttpClient(handler)
        {
            BaseAddress = baseUri,
            Timeout = TimeSpan.FromSeconds(10)
        };

        try
        {
            // 1. Inicializa sessão visitando index.html
            await client.GetAsync("html/index.html", ct);

            // 2. Obtém SessionID e TokInfo
            var sesTokXml = await client.GetStringAsync("api/webserver/SesTokInfo", ct);
            var sesTokDoc = XDocument.Parse(sesTokXml);
            var sesInfo = sesTokDoc.Root?.Element("SesInfo")?.Value ?? "";
            var tokInfo = sesTokDoc.Root?.Element("TokInfo")?.Value ?? "";

            if (string.IsNullOrWhiteSpace(tokInfo))
                return (false, "Falha ao obter TokInfo do modem.");

            if (sesInfo.StartsWith("SessionID=", StringComparison.OrdinalIgnoreCase))
            {
                var sessionValue = sesInfo["SessionID=".Length..];
                cookieContainer.Add(baseUri, new Cookie("SessionID", sessionValue, "/"));
            }

            // 3. Verifica password_type (padrão 4 para E8372)
            var passwordType = 4;
            try
            {
                using var stateReq = new HttpRequestMessage(HttpMethod.Get, "api/user/state-login");
                stateReq.Headers.TryAddWithoutValidation("__RequestVerificationToken", tokInfo);
                using var stateResp = await client.SendAsync(stateReq, ct);
                if (stateResp.IsSuccessStatusCode)
                {
                    var stateDoc = XDocument.Parse(await stateResp.Content.ReadAsStringAsync(ct));
                    if (int.TryParse(stateDoc.Root?.Element("password_type")?.Value, out var parsedType))
                        passwordType = parsedType;
                }
            }
            catch
            {
                // Mantém password_type=4 se state-login não responder
            }

            // 4. Monta payload de login
            var encodedPassword = passwordType == 4
                ? ComputeType4PasswordHash(config.ModemUsername, config.ModemPassword, tokInfo)
                : Convert.ToBase64String(Encoding.UTF8.GetBytes(config.ModemPassword));

            var loginXml =
                $"<?xml version=\"1.0\" encoding=\"UTF-8\"?>" +
                $"<request>" +
                $"<Username>{SecurityElementEscape(config.ModemUsername)}</Username>" +
                $"<Password>{encodedPassword}</Password>" +
                $"<password_type>{passwordType}</password_type>" +
                $"</request>";

            using var loginReq = new HttpRequestMessage(HttpMethod.Post, "api/user/login")
            {
                Content = new StringContent(loginXml, Encoding.UTF8, "application/xml")
            };
            loginReq.Headers.TryAddWithoutValidation("__RequestVerificationToken", tokInfo);

            using var loginResp = await client.SendAsync(loginReq, ct);
            var loginBody = await loginResp.Content.ReadAsStringAsync(ct);

            if (!loginResp.IsSuccessStatusCode || !loginBody.Contains("<response>OK</response>", StringComparison.OrdinalIgnoreCase))
            {
                return (false, $"Login no modem falhou: {loginBody}");
            }

            // 5. Extrai próximo token CSRF (header vem com tokens separados por '#')
            var nextToken = "";
            if (loginResp.Headers.TryGetValues("__RequestVerificationToken", out var headerTokens))
            {
                var raw = headerTokens.FirstOrDefault() ?? "";
                nextToken = raw.Split('#', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? "";
            }

            if (string.IsNullOrWhiteSpace(nextToken))
            {
                var refreshedXml = await client.GetStringAsync("api/webserver/SesTokInfo", ct);
                nextToken = XDocument.Parse(refreshedXml).Root?.Element("TokInfo")?.Value ?? "";
            }

            // 6. Envia comando de reboot (<Control>1</Control>)
            const string rebootXml = "<?xml version=\"1.0\" encoding=\"UTF-8\"?><request><Control>1</Control></request>";
            using var rebootReq = new HttpRequestMessage(HttpMethod.Post, "api/device/control")
            {
                Content = new StringContent(rebootXml, Encoding.UTF8, "application/xml")
            };
            rebootReq.Headers.TryAddWithoutValidation("__RequestVerificationToken", nextToken);

            using var rebootResp = await client.SendAsync(rebootReq, ct);
            var rebootBody = await rebootResp.Content.ReadAsStringAsync(ct);

            if (rebootResp.IsSuccessStatusCode && rebootBody.Contains("<response>OK</response>", StringComparison.OrdinalIgnoreCase))
            {
                return (true, "Comando de reboot enviado ao modem Huawei E8372 com sucesso.");
            }

            return (false, $"Falha ao enviar comando de reboot: {rebootBody}");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return (false, $"Erro HTTP ao comunicar com o modem: {ex.Message}");
        }
    }

    public async Task<(ModemSignalInfo? Signal, List<WifiHostInfo> WifiHosts)> GetTelemetryAsync(
        WatchdogConfig config,
        CancellationToken ct)
    {
        var hosts = new List<WifiHostInfo>();
        if (string.IsNullOrWhiteSpace(config.ModemBaseUrl))
            return (null, hosts);

        var baseUri = new Uri(config.ModemBaseUrl.TrimEnd('/') + "/");
        var cookieContainer = new CookieContainer();
        using var handler = new HttpClientHandler
        {
            CookieContainer = cookieContainer,
            UseCookies = true
        };
        using var client = new HttpClient(handler)
        {
            BaseAddress = baseUri,
            Timeout = TimeSpan.FromSeconds(5)
        };

        try
        {
            await client.GetAsync("html/index.html", ct);
            var sesTokXml = await client.GetStringAsync("api/webserver/SesTokInfo", ct);
            var sesTokDoc = XDocument.Parse(sesTokXml);
            var sesInfo = sesTokDoc.Root?.Element("SesInfo")?.Value ?? "";
            var tokInfo = sesTokDoc.Root?.Element("TokInfo")?.Value ?? "";

            if (sesInfo.StartsWith("SessionID=", StringComparison.OrdinalIgnoreCase))
            {
                cookieContainer.Add(baseUri, new Cookie("SessionID", sesInfo["SessionID=".Length..], "/"));
            }

            using var statusReq = new HttpRequestMessage(HttpMethod.Get, "api/monitoring/status");
            statusReq.Headers.TryAddWithoutValidation("__RequestVerificationToken", tokInfo);
            using var statusResp = await client.SendAsync(statusReq, ct);
            if (!statusResp.IsSuccessStatusCode)
                return (null, hosts);

            var statusDoc = XDocument.Parse(await statusResp.Content.ReadAsStringAsync(ct));
            var root = statusDoc.Root;
            if (root is null)
                return (null, hosts);

            _ = int.TryParse(root.Element("SignalIcon")?.Value, out var bars);
            _ = int.TryParse(root.Element("maxsignal")?.Value, out var maxBars);
            _ = int.TryParse(root.Element("CurrentWifiUser")?.Value, out var wifiUsers);
            var connStatus = root.Element("ConnectionStatus")?.Value ?? "";
            var netTypeCode = root.Element("CurrentNetworkType")?.Value ?? "";

            var info = new ModemSignalInfo
            {
                SignalBars = bars,
                MaxSignalBars = maxBars > 0 ? maxBars : 5,
                CurrentWifiUsers = wifiUsers,
                IsConnected = connStatus == "901",
                NetworkType = MapNetworkType(netTypeCode)
            };

            using var sigReq = new HttpRequestMessage(HttpMethod.Get, "api/device/signal");
            sigReq.Headers.TryAddWithoutValidation("__RequestVerificationToken", tokInfo);
            using var sigResp = await client.SendAsync(sigReq, ct);
            if (sigResp.IsSuccessStatusCode)
            {
                var sigDoc = XDocument.Parse(await sigResp.Content.ReadAsStringAsync(ct));
                var sigRoot = sigDoc.Root;
                if (sigRoot is not null)
                {
                    info.Rsrp = sigRoot.Element("rsrp")?.Value ?? "";
                    info.Rsrq = sigRoot.Element("rsrq")?.Value ?? "";
                    info.Rssi = sigRoot.Element("rssi")?.Value ?? "";
                    info.Sinr = sigRoot.Element("sinr")?.Value ?? "";

                    info.RssiDbm = ParseNumericSignal(info.Rssi);
                    info.RsrpDbm = ParseNumericSignal(info.Rsrp);
                    info.SinrDb = ParseNumericSignal(info.Sinr);
                }
            }

            // Só autentica e busca lista detalhada de clientes Wi-Fi se houver usuários conectados e senha configurada
            if (wifiUsers > 0 && !string.IsNullOrWhiteSpace(config.ModemPassword) && !string.IsNullOrWhiteSpace(tokInfo))
            {
                var pwHash = ComputeType4PasswordHash(config.ModemUsername, config.ModemPassword, tokInfo);
                var loginXml =
                    $"<?xml version=\"1.0\" encoding=\"UTF-8\"?>" +
                    $"<request><Username>{SecurityElementEscape(config.ModemUsername)}</Username>" +
                    $"<Password>{pwHash}</Password><password_type>4</password_type></request>";

                using var loginReq = new HttpRequestMessage(HttpMethod.Post, "api/user/login")
                {
                    Content = new StringContent(loginXml, Encoding.UTF8, "application/xml")
                };
                loginReq.Headers.TryAddWithoutValidation("__RequestVerificationToken", tokInfo);

                using var loginResp = await client.SendAsync(loginReq, ct);
                if (loginResp.IsSuccessStatusCode)
                {
                    var hostXml = await client.GetStringAsync("api/wlan/host-list", ct);
                    var hostDoc = XDocument.Parse(hostXml);
                    foreach (var h in hostDoc.Descendants("Host"))
                    {
                        _ = int.TryParse(h.Element("AssociatedTime")?.Value, out var assocSec);
                        hosts.Add(new WifiHostInfo
                        {
                            MacAddress = h.Element("MacAddress")?.Value ?? "",
                            IpAddress = h.Element("IpAddress")?.Value ?? "",
                            HostName = h.Element("HostName")?.Value ?? "",
                            AssociatedSeconds = assocSec
                        });
                    }
                }
            }

            return (info, hosts);
        }
        catch
        {
            return (null, hosts);
        }
    }

    private static int? ParseNumericSignal(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        var clean = new string(raw.Where(c => char.IsDigit(c) || c == '-').ToArray());
        return int.TryParse(clean, out var val) ? val : null;
    }

    private static string MapNetworkType(string code) => code switch
    {
        "19" => "4G/LTE",
        "101" => "4G+",
        "9" or "10" => "HSPA+",
        "4" or "5" or "6" or "7" => "3G",
        "1" or "2" or "3" => "2G",
        _ => string.IsNullOrEmpty(code) ? "Desconhecido" : $"Tipo {code}"
    };

    private static string ComputeType4PasswordHash(string username, string password, string token)
    {
        var pwSha256B64 = Sha256HexLowerBase64(password);
        return Sha256HexLowerBase64(username + pwSha256B64 + token);
    }

    private static string Sha256HexLowerBase64(string input)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(input));
        var hex = Convert.ToHexString(hash).ToLowerInvariant();
        return Convert.ToBase64String(Encoding.UTF8.GetBytes(hex));
    }

    private static string SecurityElementEscape(string value) =>
        System.Security.SecurityElement.Escape(value) ?? "";
}
