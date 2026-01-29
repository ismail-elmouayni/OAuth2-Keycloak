# Stage 1: Build the application
FROM mcr.microsoft.com/dotnet/sdk:9.0 AS build
WORKDIR /app

# Copy project file and restore dependencies first (layer caching optimization)
COPY MyApi.csproj .
RUN dotnet restore

# Copy all source files and build for release
COPY . .
RUN dotnet publish -c Release -o /out

# Stage 2: Create the runtime image (smaller, faster)
FROM mcr.microsoft.com/dotnet/aspnet:9.0
WORKDIR /app

# Copy only the published output
COPY --from=build /out .

# Expose the port the app listens on
EXPOSE 5000

# Start the application
ENTRYPOINT ["dotnet", "MyApi.dll"]