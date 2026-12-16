CasaOsMonitor
=============

Repositório destinado a criar uma tela para resumir tudo que um homelab está usando, destinado a ser usado em uma pequena tela ou tablete junto ao homelab.

Painel em Blazor (.NET 10) que roda num container no próprio servidor e atualiza sozinho a cada 5 segundos.
Lê os dados direto do Linux (`/proc`), sem depender da API do CasaOS.

O que mostra:

- CPU (total e por núcleo), memória, swap e discos
- NAS (SMB/CIFS): capacidade, leitura/escrita e latência
- Containers Docker: rodando, parados ou com problema, com CPU e RAM
- Spotify: música atual com anterior, pausar e próxima (conta Premium)
- Widgets que podem ser arrastados e redimensionados (botão **Editar layout**)

Rodando num servidor CasaOS:

![Painel rodando em produção](docs/screenshots/producao.png)

Modo demonstração (dados simulados), no computador e em tela estreita:

<p>
  <img src="docs/screenshots/desktop.png" alt="Painel no computador, dados simulados" width="62%">
  <img src="docs/screenshots/celular.png" alt="Painel em tela estreita, dados simulados" width="30%">
</p>

Rodar no PC (desenvolvimento)
-----------------------------

Precisa do [.NET 10 SDK](https://dotnet.microsoft.com/download).

```powershell
dotnet watch --project src/CasaOSMon
```

Abra `http://localhost:5051`. Sem `/proc` (Windows), o painel usa dados simulados.

Rodar no servidor
-----------------

Precisa de Docker com Compose no servidor e acesso SSH a ele.

1. Crie um arquivo `.env` na raiz do projeto (ele não vai para o Git):

   ```ini
   # Pasta do NAS no servidor (descubra com: findmnt -t cifs,smb3)
   NAS_PATH=/mnt/nas
   # Nome do card do NAS
   NAS_LABEL=NAS
   # Opcional: Client ID do app do Spotify. Vazio = widget desligado
   SPOTIFY_CLIENT_ID=
   ```

2. Confira as pastas montadas no `docker-compose.yml` (`/DATA`, `/mnt/Storage1`) e ajuste para os discos do seu servidor.

3. Rode o deploy a partir do Windows. Ele compila aqui, envia por SSH e sobe os containers:

   ```powershell
   powershell -ExecutionPolicy Bypass -File .\deploy.ps1 -User <usuario-ssh> -Server <ip-do-servidor>
   ```

4. Abra `http://<ip-do-servidor>:8090`.

Tudo do servidor entra **somente leitura**. O Docker é lido por um `docker-socket-proxy` que só aceita consultas,
nunca pelo `docker.sock` direto.

Spotify (opcional)
------------------

1. Crie um app em <https://developer.spotify.com/dashboard> com o Redirect URI `http://127.0.0.1:8888/callback` e a **Web API** marcada.
2. Copie o Client ID para `SPOTIFY_CLIENT_ID` no `.env`.
3. Em **User Management** do app, adicione o e-mail da sua conta do Spotify.
4. Faça o deploy, clique em **Entrar com Spotify** no painel e autorize. A página seguinte dá erro de conexão:
   é o esperado. Copie o endereço dela (tem `?code=`) e cole no painel.

O login fica salvo no servidor e só precisa ser feito uma vez.
