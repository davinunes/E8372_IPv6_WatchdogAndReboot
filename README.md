# IPv6 DDNS Watchdog (Windows Service + Tray)

Solução em .NET 8 composta por um **Windows Service** (`Ipv6WatchdogService`) e um aplicativo de bandeja (**System Tray**, `Ipv6Watchdog.Tray`) para:

1. **Polling DDNS IPv6**: seleciona o endereço IPv6 público estável (`2804:*`, `Preferred`, não-aleatório) e dispara conexão TCP para o endpoint configurado (por padrão `[2804:6368:c0:8::2]:3030`). Conexão aceita ou `ConnectionRefused` conta como sucesso.
2. **Verificação opcional via Ping IPv6 (Google DNS)**: se o destino falhar, testa `2001:4860:4860::8888`. Se o Google responder, evita reiniciar o modem por falso-positivo (problema no destino remoto).
3. **Auto-recuperação do Modem Huawei E8372**: após `N` falhas consecutivas confirmadas, autentica via HTTP (`password_type=4`) em `http://192.168.1.1` e envia `<Control>1</Control>` para `/api/device/control`, aguardando o cooldown pós-reboot.
4. **Fallback opcional**: pode reiniciar o adaptador de rede no Windows via `netsh` caso o modem não responda via HTTP.
5. **Tray App com Modal de Configurações**: exibe ícone colorido por status, notificações na bandeja, visualizador de logs ao vivo e modal para alterar IPv6 destino, porta, ping do Google DNS e credenciais do modem.

## Instalação (como Administrador)

Com o SDK do **.NET 8** instalado no Windows:

```powershell
cd Ipv6Watchdog\scripts
.\install.ps1
```

Após instalar, clique com o botão direito no ícone da bandeja -> **Configurações...** e informe a senha do modem Huawei.

Os logs diários ficam em `C:\ProgramData\Ipv6Watchdog\logs\`.
