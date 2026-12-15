FROM debian:trixie-slim
COPY target/release/server /usr/local/bin/server
USER 65534:65534
EXPOSE 8080
ENTRYPOINT ["/usr/local/bin/server", "0.0.0.0:8080", "7"]
