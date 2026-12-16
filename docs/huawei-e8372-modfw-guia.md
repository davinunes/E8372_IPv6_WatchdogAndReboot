# Guia de Referência — ModFW, Entware e CLAT no Huawei E8372

Anotações técnicas sobre modificação de firmware no **Huawei E8372** (Hardware `CL1E8372HM`, Software stock Vivo `21.200.05.01.149`, UI Web `17.100.08.01.149`).

---

## 1. Situação Atual (Stock + Vivo IPv6-Only)
- **APN ativa:** `zap.vivo.com.br` (`iptype = 2` / IPv4+IPv6), porém a rede da Vivo entrega apenas contexto **IPv6** (sem IPv4/CGNAT).
- **CLAT / 464XLAT:** o firmware original do E8372 **não** possui daemon CLAT embutido (ao contrário de roteadores CPE como B311/B312).
- **ModFW + CLAT:** os firmwares modificados da comunidade também **não** trazem CLAT pronto para traduzir IPv4 local sobre o IPv6-only da operadora. Para ter IPv4 nessa rede sem perder o IPv6 direto:
  - Usar um roteador **OpenWrt** com pacote `464xlat` conectado ao modem, **ou**
  - Usar túnel sobre IPv6 no PC (ex.: Cloudflare WARP) / DNS64+NAT64.

---

## 2. O que o ModFW Desbloqueia
- **Trava de Banda LTE (Band Locking)** e modo *4G Only* (útil para estabilizar conexões em torres instáveis).
- **Acesso Root (ADB / Telnet / SSH)** com BusyBox completo e `iptables`/`ip6tables`.
- **Comandos AT diretos**, trava de TTL/Hop Limit, troca/reparo de IMEI, DNS customizado (`dnsmasq` / `stubby`).
- **Suporte a `TUN/TAP` + `ext4` no slot microSD:** permite montar o microSD em `/opt` com **Entware (`opkg`)** e rodar pacotes leves (OpenVPN, WireGuard em *userspace*, ZeroTier, etc. — com atenção ao limite de CPU/RAM e aquecimento).
- **Compatibilidade com API REST:** mantém os mesmos endpoints XML `/api/...` da Huawei, continuando compatível com o `Ipv6Watchdog`.
- **Idiomas da WebUI:** Russo e Inglês nativos; a maioria dos pacotes multilíngues também inclui Português.

---

## 3. Como é a Instalação no `21.200.05.01.149`
Firmwares `21.200.xx` possuem trava de assinatura no bootloader que bloqueia atualização direta pela USB (*Error 10 / 19 / 21*).

1. **Método da agulha (*Needle Method*):**
   - Não precisa de adaptador USB-TTL/Serial nem solda.
   - Abrir a carcaça do modem, encostar o *testpoint* de **BOOT** no **GND** (blindagem metálica da USB) e plugar na USB segurando por 2–5 segundos antes de soltar.
   - O modem entra em modo de emergência pela própria USB (exige drivers seriais Huawei `FcSerialDrv` / *Datacard Drivers* no Windows, ou usar Linux).
2. **Injeção do bootloader seguro:** usar `balong_usbdload` com `usblsafe` específico para o E8372h.
3. **Downgrade/Transição e Flash:** gravar firmware de transição (ex.: `21.110`) e depois o ModFW + WebUI modificada.

> **Aviso:** Só execute o procedimento tendo um link de internet reserva (ex.: celular), pois o `github.com` não possui IPv6 nativo e qualquer erro no flash exige recuperação via *testpoint*.

---

## 4. Fontes e Links Confiáveis
- **Organização GitHub:** https://github.com/Huawei-LTE-routers-mods
- **Kitchen (gera o ModFW a partir da firmware original):** https://github.com/Huawei-LTE-routers-mods/huawei_balong_modfw_kitchen
- **Documentação geral:** https://github.com/Huawei-LTE-routers-mods/README
- **Lista de firmwares originais Huawei:** https://gist.github.com/ValdikSS/f0f0d5ab9444b74ffedb7a41572bbbb5
- **Fórum 4PDA (binários prontos, `usblsafe`, firmwares de transição e drivers):** tópico *Huawei E8372 (МТС 8211F)* (seção *Шапка*; exige conta gratuita para downloads).
