FROM mcr.microsoft.com/dotnet/sdk:10.0.401 AS build
WORKDIR /source
COPY backend/NuGet.Config backend/
COPY backend/Shared/HackthonSpurs.Resources/ backend/Shared/HackthonSpurs.Resources/
COPY backend/Core/HackthonSpurs.Domain/ backend/Core/HackthonSpurs.Domain/
COPY backend/Core/HackthonSpurs.Application/ backend/Core/HackthonSpurs.Application/
COPY backend/Hosts/HackthonSpurs.Worker/ backend/Hosts/HackthonSpurs.Worker/
COPY backend/Adapters/HackthonSpurs.Persistence/ backend/Adapters/HackthonSpurs.Persistence/
COPY backend/Testing/HackthonSpurs.Reader.Fixture/worker-demo.csv backend/Testing/HackthonSpurs.Reader.Fixture/
RUN dotnet publish backend/Hosts/HackthonSpurs.Worker -c Release -o /publish

# Separate build: the native image dependency is absent from the fixture and index workers.
FROM build AS bilevel-build
COPY backend/OCR/HackthonSpurs.Ocr.Bilevel/ backend/OCR/HackthonSpurs.Ocr.Bilevel/
# Keep the stable executable path the OCR worker invokes; the apphost loads the renamed assembly.
RUN dotnet publish backend/OCR/HackthonSpurs.Ocr.Bilevel -c Release -o /bilevel \
    && mv /bilevel/HackthonSpurs.Ocr.Bilevel /bilevel/OcrBilevel

FROM mcr.microsoft.com/dotnet/aspnet:10.0.11 AS runtime
RUN apt-get update && DEBIAN_FRONTEND=noninteractive apt-get install -y --no-install-recommends libgssapi-krb5-2 && rm -rf /var/lib/apt/lists/*
WORKDIR /app
ENTRYPOINT ["dotnet", "HackthonSpurs.Worker.dll"]

# The opt-in local PDF lane needs no Office renderer, model service or API credential.
FROM runtime AS local-pdf
RUN apt-get update && DEBIAN_FRONTEND=noninteractive apt-get install -y --no-install-recommends \
    poppler-utils fonts-liberation tesseract-ocr tesseract-ocr-eng tesseract-ocr-fra tesseract-ocr-spa \
    && rm -rf /var/lib/apt/lists/*
COPY --from=build /publish .
USER $APP_UID

# Only the optional SPUR lane needs document layout and PDF rasterization.
FROM runtime AS render-tools
RUN apt-get update && DEBIAN_FRONTEND=noninteractive apt-get install -y --no-install-recommends \
    libreoffice-writer libreoffice-calc libreoffice-impress poppler-utils fonts-liberation \
    && rm -rf /var/lib/apt/lists/*

FROM render-tools AS document-ocr
RUN apt-get update && DEBIAN_FRONTEND=noninteractive apt-get install -y --no-install-recommends \
    optipng libjpeg-turbo-progs python3-pil && rm -rf /var/lib/apt/lists/*
COPY --from=bilevel-build /bilevel /app/bilevel
COPY backend/Hosts/HackthonSpurs.Worker/Ocr/Rendering/split_band.py /app/
COPY --from=build /publish .
USER $APP_UID

FROM runtime AS fixture
COPY --from=build /publish .
USER $APP_UID
