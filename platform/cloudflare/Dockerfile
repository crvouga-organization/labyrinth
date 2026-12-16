FROM --platform=linux/amd64 ubuntu:26.04@sha256:a8417def3fc37c2d8cf513fe69ef871d415a45a27847779fae461c5047710edd
WORKDIR /opt/labyrinth
COPY room.sh /opt/room.sh
COPY Server/ ./
RUN test -x /usr/bin/taskset && test -x ./LabyrinthServer && test -s ./UnityPlayer.so && test -s ./GameAssembly.so && chmod a=r /opt/room.sh && chmod -R a=rX /opt/labyrinth
ENV HOME=/tmp XDG_CONFIG_HOME=/tmp/config XDG_CACHE_HOME=/tmp/cache XDG_DATA_HOME=/tmp/data
USER 65534:65534
EXPOSE 8080
ENTRYPOINT ["/bin/sh", "/opt/room.sh", "/opt/labyrinth/LabyrinthServer", "-batchmode", "-nographics", "-noaudio", "-job-worker-count", "1", "-logFile", "-"]
