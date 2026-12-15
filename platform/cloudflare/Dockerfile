FROM ubuntu:26.04@sha256:a8417def3fc37c2d8cf513fe69ef871d415a45a27847779fae461c5047710edd
COPY --chmod=0555 target/release/server /usr/local/bin/server
USER 65534:65534
EXPOSE 8080
ENTRYPOINT ["/usr/local/bin/server", "0.0.0.0:8080", "7"]
