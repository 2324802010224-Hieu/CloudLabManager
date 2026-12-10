FROM alpine:3.22
RUN apk add --no-cache git git-daemon
USER 65534:65534
