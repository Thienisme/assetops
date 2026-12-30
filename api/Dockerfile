# Build từ thư mục gốc của repo, vì cần global.json và Directory.Build.props:
#   docker build -f api/Dockerfile -t assetops-api .

FROM mcr.microsoft.com/dotnet/sdk:10.0-noble AS build
WORKDIR /src

# Chép file dự án trước để Docker dùng lại lớp restore khi chỉ đổi code.
COPY global.json Directory.Build.props ./
COPY api/AssetOps.Api.csproj api/
# ReadyToRun biên dịch sẵn code, vì CPU của gói miễn phí yếu mà API khởi động lại mỗi lần thức dậy.
RUN dotnet restore api/AssetOps.Api.csproj --runtime linux-x64 -p:PublishReadyToRun=true

COPY api/ api/
RUN dotnet publish api/AssetOps.Api.csproj --no-restore --configuration Release --output /app \
    --runtime linux-x64 --self-contained false -p:PublishReadyToRun=true

FROM mcr.microsoft.com/dotnet/aspnet:10.0-noble
WORKDIR /app
COPY --from=build /app .

# User thường có sẵn trong image của Microsoft.
USER $APP_UID

# Cần shell để đọc PORT lúc chạy. exec để dotnet thay thế shell và nhận trực tiếp tín hiệu dừng.
ENTRYPOINT ["sh", "-c", "ASPNETCORE_HTTP_PORTS=${PORT:-8080} exec dotnet AssetOps.Api.dll"]
