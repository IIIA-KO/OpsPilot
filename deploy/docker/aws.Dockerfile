# The images for AWS: the normal ones plus the certificate that proves the identity of the managed database.
# A new certificate file changes the checksum and stops the build, so that somebody looks at it.
ARG API_IMAGE=opspilot-api:dev
ARG WORKER_IMAGE=opspilot-worker:dev

FROM scratch AS certificate
ADD --chmod=644 --checksum=sha256:8d8dc42958c7b9351846609d552b4b38f3b19c92c9d4816b2f814fd148fe18be \
    https://truststore.pki.rds.amazonaws.com/eu-north-1/eu-north-1-bundle.pem /rds.pem

# Fargate gives a volume the owner that the folder has here. Without VOLUME it belongs to root.
FROM ${API_IMAGE} AS api
COPY --from=certificate /rds.pem /etc/ssl/rds.pem
VOLUME ["/keys", "/tmp"]

FROM ${WORKER_IMAGE} AS worker
COPY --from=certificate /rds.pem /etc/ssl/rds.pem
VOLUME ["/tmp"]

# Alpine, because the Debian image contains Perl, and its critical findings stop the deployment.
FROM postgres:17.12-alpine AS database
# The official image gets security updates of Alpine late.
RUN apk upgrade --no-cache
COPY --from=certificate /rds.pem /etc/ssl/rds.pem
COPY --chmod=755 deploy/docker/postgres/init-app-role.sh /init-app-role.sh
VOLUME ["/tmp"]
USER postgres
ENTRYPOINT ["/init-app-role.sh"]
