# One Dockerfile for every external service. Build one with:
#   docker build --build-arg PROJECT=Cardinal.Simulators.Aardvark -t cardinal-aardvark .
# or build them all with compose.yaml.
#
# Each service is compiled with Native AOT to a single native executable, then copied onto the
# chiseled runtime-deps image: no .NET runtime, no shell, no package manager, and a non-root user.
# Native AOT can't cross-compile between operating systems, so the build runs in Linux, here.

ARG PROJECT

FROM mcr.microsoft.com/dotnet/sdk:11.0-resolute-aot AS build
ARG PROJECT
WORKDIR /source

# Restore first, from the project files alone, so a code change doesn't re-download packages.
COPY global.json .editorconfig ./
COPY src/Cardinal.FailureSimulator/Cardinal.FailureSimulator.csproj src/Cardinal.FailureSimulator/
COPY src/${PROJECT}/${PROJECT}.csproj src/${PROJECT}/
RUN dotnet restore src/${PROJECT}/${PROJECT}.csproj --use-current-runtime

COPY src/ src/
RUN dotnet publish src/${PROJECT}/${PROJECT}.csproj --no-restore --use-current-runtime -c Release -o /app \
	# The entry point is the same in every image. Renaming the file doesn't change the application's
	# name, which the failure dashboard shows.
	&& mv /app/${PROJECT} /app/service \
	# Debug symbols and the IIS config, if any, aren't needed to run it.
	&& rm -f /app/*.dbg /app/*.pdb /app/web.config

FROM mcr.microsoft.com/dotnet/runtime-deps:11.0-resolute-chiseled
WORKDIR /app
COPY --from=build /app .
USER $APP_UID
# The base image sets ASPNETCORE_HTTP_PORTS=8080.
EXPOSE 8080
ENTRYPOINT ["./service"]
