FROM ubuntu:22.04@sha256:f8094bc50f643efc04935a4bc01e4050c7e117cfaefc6653c8215aa876f7762f
RUN apt-get update \
    && DEBIAN_FRONTEND=noninteractive apt-get install -y --no-install-recommends \
        build-essential gcc-mingw-w64-x86-64-win32 binutils-mingw-w64-x86-64 \
        pkg-config nasm ca-certificates xz-utils \
    && rm -rf /var/lib/apt/lists/*
