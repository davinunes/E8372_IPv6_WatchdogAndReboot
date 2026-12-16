# API REST (XML) — Huawei E8372

Documentação dos endpoints testados e validados no modem **Huawei E8372** (Hardware `CL1E8372HM`, Software `21.200.05.01.149`, UI Web `17.100.08.01.149`).

---

## 1. Endereços de Acesso (Transporte)

| Endereço | Resultado | Observação |
| :--- | :--- | :--- |
| `http://192.168.1.1` | Funciona (HTTP 200) | Recomendado (interface LAN IPv4). |
| `http://[fe80::babc:1bff:fe2b:d053%<IfIndex>]` | Funciona (HTTP 200) | IPv6 Link-Local fixo derivado do MAC LAN; exige o índice da interface no Windows (ex: `%11`). |
| `http://[<WanIPv6Address>]` | Bloqueado (`100003`) | O servidor web retorna `<error><code>100003</code></error>` (acesso negado na WAN por segurança). |

---

## 2. Fluxo de Sessão e Autenticação

Todos os endpoints abaixo usam `Content-Type: application/xml` e retornam XML (`UTF-8`).

### 2.1. Inicializar Cookie de Sessão
1. `GET /html/index.html` — inicializa a sessão no servidor web.
2. `GET /api/webserver/SesTokInfo`
   - **Resposta:**
     ```xml
     <response>
       <SesInfo>SessionID=...</SesInfo>
       <TokInfo>...</TokInfo>
     </response>
     ```
   - Adicione `SessionID=<valor>` no `CookieContainer` (ou header `Cookie: SessionID=...`).
   - Envie o `<TokInfo>` no header HTTP `__RequestVerificationToken` nas requisições seguintes.

> **Nota:** Sem o cookie `SessionID` válido, os endpoints protegidos retornam `<error><code>125002</code></error>`.

### 2.2. Verificar Estado de Login (`GET /api/user/state-login`)
- **Headers:** `Cookie: SessionID=...`, `__RequestVerificationToken: <TokInfo>`
- **Resposta (deslogado):**
  ```xml
  <response>
    <State>-1</State>
    <Username></Username>
    <password_type>4</password_type>
  </response>
  ```
- **Resposta (logado):** `<State>0</State>` e `<Username>admin</Username>`.

### 2.3. Login (`POST /api/user/login`)
Como `password_type` é **`4`**, a senha deve ser codificada em duas etapas com SHA-256 (hexadecimal minúsculo) + Base64:

1. `pw_hash = Base64(UTF8(LowerHex(SHA256(password))))`
2. `final_pw = Base64(UTF8(LowerHex(SHA256(username + pw_hash + TokInfo))))`

- **Headers:** `Cookie: SessionID=...`, `__RequestVerificationToken: <TokInfo>`
- **Body:**
  ```xml
  <?xml version="1.0" encoding="UTF-8"?>
  <request>
    <Username>admin</Username>
    <Password>{final_pw}</Password>
    <password_type>4</password_type>
  </request>
  ```
- **Resposta:** `<response>OK</response>`
- **Importante:** O header de resposta `__RequestVerificationToken` retorna uma lista de tokens separados por `#` (ex.: `tok1#tok2#...`). Use o **primeiro token** antes de `#` para o próximo `POST` autenticado (ou consulte `/api/webserver/SesTokInfo` novamente).

---

## 3. Monitoramento e Sinal 4G (Leitura)

Estes endpoints funcionam com a sessão inicializada (`SesTokInfo`), mesmo sem login (`State = -1`):

### 3.1. Status Geral da Conexão (`GET /api/monitoring/status`)
Principais campos retornados:
- `<ConnectionStatus>`: `901` = conectado
- `<SignalIcon>` / `<maxsignal>`: barras de sinal atuais / máximo (ex.: `3` de `5`)
- `<CurrentNetworkType>`: `19` = 4G/LTE (`<CurrentNetworkTypeEx>101</CurrentNetworkTypeEx>`)
- `<WanIPv6Address>`: endereço IPv6 público atual atribuído ao modem
- `<PrimaryIPv6Dns>` / `<SecondaryIPv6Dns>`: DNS IPv6 da operadora

### 3.2. Métricas de Rádio / Sinal 4G (`GET /api/device/signal`)
Principais campos retornados:
- `<rsrp>`: potência do sinal de referência (ex.: `-96dBm`)
- `<rsrq>`: qualidade do sinal de referência (ex.: `-14dB`)
- `<rssi>`: intensidade total recebida (ex.: `-63dBm`)
- `<sinr>`: relação sinal-ruído (ex.: `17dB`)
- `<pci>`, `<cell_id>`, `<mode>`: identificadores da célula e modo de operação

### 3.3. Perfis de APN e Operadora (Autenticado)
- `GET /api/dialup/profiles`: lista os perfis de APN (`<ApnName>`, `<Username>`, `<Password>`, `<ReadOnly>`, `<iptype>` onde `0`=IPv4, `1`=IPv6, `2`=IPv4+IPv6).
- `GET /api/net/current-plmn`: operadora atual (`<FullName>`, `<Numeric>`).

### 3.4. Clientes Wi-Fi Conectados (`GET /api/wlan/host-list`, Autenticado)
Retorna `<Hosts>` com os dispositivos conectados no Wi-Fi do modem (`<MacAddress>`, `<IpAddress>`, `<HostName>`, `<AssociatedTime>`). Quando não há clientes conectados, retorna `<Hosts></Hosts>`.

---

## 4. Controle do Dispositivo (Autenticado)

### 4.1. Reiniciar o Modem (`POST /api/device/control`)
Requer sessão autenticada (`POST /api/user/login` prévio) e `__RequestVerificationToken` atualizado.

- **Body:**
  ```xml
  <?xml version="1.0" encoding="UTF-8"?>
  <request>
    <Control>1</Control>
  </request>
  ```
- **Resposta esperada:** `<response>OK</response>`
