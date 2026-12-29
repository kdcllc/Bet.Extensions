#------------------------------------------------------------------------------------------------------------------------
#
# USAGE:        This Dockerfile builds the sample for hosting application inside of Kubernetes Cluster.
#               - demo for ML.NET building models for SentimentModel
#               - Azure Key Vault
#               - Azure Blob Storage
#               - OpenTelemetry
#
# NOTE:         Please run commands from root of the solution.
#
# BUILD:        docker build --rm -f "src/Bet.Hosting.Sample/Dockerfile" -t kdcllc/bet:hosting .
#
# RUN:          docker run -d --name bet.hosting.sample kdcllc/bet:hosting --runAsCronJob=false
#               docker push kdcllc/bet:hosting
#
# NOTE:         PublishTrimmed is not used because ML.NET relies on reflection.
#------------------------------------------------------------------------------------------------------------------------
ARG PROJECT_PATH=src/Bet.Hosting.Sample/Bet.Hosting.Sample.csproj

FROM mcr.microsoft.com/dotnet/sdk:10.0-alpine AS builder
ARG PROJECT_PATH
WORKDIR /src
COPY . .
RUN dotnet publish "${PROJECT_PATH}" -c Release -r linux-musl-x64 --self-contained true -o /app/out

# https://hub.docker.com/_/microsoft-dotnet-runtime-deps/
FROM mcr.microsoft.com/dotnet/runtime-deps:10.0-alpine AS runtime
WORKDIR /app
COPY --from=builder /app/out ./
ENTRYPOINT ["./Bet.Hosting.Sample"]
