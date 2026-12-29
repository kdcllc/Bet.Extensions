#------------------------------------------------------------------------------------------------------------------------
#
# USAGE:        Creates Docker image for building and packing the Nuget Packages.
#               1. Build the image
#               2. Run the container to get the packages out of the image.
#
# BUILD:        docker build -t kdcllc/bet:nuget-build -f "Dockerfile" --build-arg VERSION=4.0.0-preview1 --build-arg NUGET_RESTORE="-v=m" .
#
# RUN:          1. docker run -d --name bet.nuget.build kdcllc/bet:nuget-build
#               2. docker cp bet.nuget.build:/app/nugets ${PWD}/packages
#------------------------------------------------------------------------------------------------------------------------

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS builder

ARG VERSION=5.0.0
ARG NUGET_RESTORE="-v=m"
WORKDIR /app

COPY . .

RUN dotnet restore Bet.Extensions.sln ${NUGET_RESTORE} \
 && dotnet build Bet.Extensions.sln -c Release --no-restore -p:Version=${VERSION} \
 && dotnet pack Bet.Extensions.sln -c Release --no-build -p:Version=${VERSION} -o /app/nugets
