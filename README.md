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
- Filmes do TMDB: populares ou de uma lista, com pôster, ano e nota
- Widgets que podem ser arrastados e redimensionados (botão **Editar layout**)

Rodando num servidor CasaOS:

![Painel rodando em produção](docs/screenshots/producao.png)

Modo demonstração (dados simulados), no computador e em tela estreita:

<p>
  <img src="docs/screenshots/desktop.png" alt="Painel no computador, dados simulados" width="62%">
  <img src="docs/screenshots/celular.png" alt="Painel em tela estreita, dados simulados" width="30%">
</p>

Instalar no CasaOS (copiar e colar)
-----------------------------------

1. No CasaOS, abra a **App Store**, clique no **+** (canto superior direito) e em **Install a customized app**.
2. Clique em **Import** e cole o conteúdo de [`casaos-compose.yml`](casaos-compose.yml).
3. Ajuste a pasta do NAS (`/mnt/nas`) ou apague essas linhas se não tiver NAS. O Client ID do Spotify e o token do TMDB são opcionais.
4. Clique em **Install** e abra pelo ícone no painel (porta `8090`).

A imagem `ghcr.io/zezao1224/casaosmonitor` é publicada a cada push no `main` (amd64 e arm64).
Para atualizar, basta atualizar o app no CasaOS.

Rodar no PC (desenvolvimento)
-----------------------------

Precisa do [.NET 10 SDK](https://dotnet.microsoft.com/download).

```powershell
dotnet watch --project src/CasaOSMon
```

Abra `http://localhost:5051`. Sem `/proc` (Windows), o painel usa dados simulados.

Rodar no servidor a partir do código
------------------------------------

Para testar mudanças sem esperar a imagem publicada. Precisa de Docker com Compose no servidor e acesso SSH a ele.

1. Crie um arquivo `.env` na raiz do projeto (ele não vai para o Git):

   ```ini
   # Pasta do NAS no servidor (descubra com: findmnt -t cifs,smb3)
   NAS_PATH=/mnt/nas
   # Nome do card do NAS
   NAS_LABEL=NAS
   # Opcional: Client ID do app do Spotify. Vazio = widget desligado
   SPOTIFY_CLIENT_ID=
   # Opcional: token do TMDB (widget de filmes) e ID de uma lista. Vazio = desligado / populares
   TMDB_TOKEN=
   TMDB_LIST_ID=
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
2. Copie o Client ID para `Monitor__Spotify__ClientId` no CasaOS (ou `SPOTIFY_CLIENT_ID` no `.env`, se usar o deploy).
3. Em **User Management** do app, adicione o e-mail da sua conta do Spotify.
4. Faça o deploy, clique em **Entrar com Spotify** no painel e autorize. A página seguinte dá erro de conexão:
   é o esperado. Copie o endereço dela (tem `?code=`) e cole no painel.

O login fica salvo no servidor e só precisa ser feito uma vez.

Filmes do TMDB (opcional)
-------------------------

1. Crie uma conta em <https://www.themoviedb.org> e abra **Settings → API** (peça acesso à API, se ainda não tiver).
2. Copie o **API Read Access Token** (o token longo, não a "API Key") para `Monitor__Tmdb__Token` no CasaOS
   (ou `TMDB_TOKEN` no `.env`, se usar o deploy). Ele é secreto: não coloque em arquivo do Git.
3. Opcional: para mostrar uma lista sua, coloque o número dela (o de `themoviedb.org/list/<número>`)
   em `Monitor__Tmdb__ListId` (ou `TMDB_LIST_ID`). Vazio = filmes populares.

O painel busca os filmes a cada 30 minutos. Sem token o widget não aparece (no modo simulado, mostra filmes de demonstração).
Para testar no PC com um token de verdade, sem gravá-lo no projeto:

```powershell
$env:Monitor__Tmdb__Token = "<seu token>"; dotnet run --project src/CasaOSMon
```

This product uses the TMDB API but is not endorsed or certified by TMDB.
