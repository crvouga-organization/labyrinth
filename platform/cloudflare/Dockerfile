FROM debian:trixie-slim@sha256:8aa5a7bf5a1955bddbe7d74fcdd0b91ab30e74362a8b73af672b0481b35b44a0
COPY --chmod=0555 target/release/server /usr/local/bin/server
USER 65534:65534
EXPOSE 8080
ENTRYPOINT ["/usr/local/bin/server", "0.0.0.0:8080", "7"]
