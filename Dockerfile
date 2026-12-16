# O app é compilado fora (deploy.ps1 roda "dotnet publish" para a pasta publish/).
# Aqui só entra o resultado: imagem pequena, sem SDK, e o servidor não precisa compilar nada.
# O publish é "portátil" (sem RID), então a mesma pasta serve para amd64 e arm64.
FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY publish/ .

# Pasta de dados (sessão do Spotify). O volume nomeado herda esse dono, então o app consegue gravar sem root.
RUN mkdir -p /app/data && chown "$APP_UID" /app/data && chmod 700 /app/data

ENV ASPNETCORE_HTTP_PORTS=8080 \
    Monitor__ProcPath=/host/proc
EXPOSE 8080

# Roda sem root. Os arquivos de /proc usados aqui podem ser lidos por qualquer usuário.
USER $APP_UID

HEALTHCHECK --interval=30s --timeout=5s --start-period=15s --retries=3 \
    CMD ["dotnet", "CasaOSMon.dll", "--healthcheck"]

ENTRYPOINT ["dotnet", "CasaOSMon.dll"]
