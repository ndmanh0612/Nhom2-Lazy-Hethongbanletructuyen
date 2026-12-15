#!/bin/sh
# ==============================================================================
# PhoneStore — Sao lưu PostgreSQL và ảnh MinIO định kỳ
#
# Cài đặt cron trên VPS (chạy mỗi ngày lúc 02:00 sáng):
#   0 2 * * * /path/to/repo/docker/backup.sh >> /var/log/phonestore-backup.log 2>&1
#
# Tuỳ chọn biến môi trường:
#   BACKUP_DIR=/var/backups/phonestore
#   POSTGRES_USER=postgres
#   POSTGRES_DB=phonestore_db
#   RETENTION_DAYS=7
# ==============================================================================

set -eu

BACKUP_DIR="${BACKUP_DIR:-/var/backups/phonestore}"
POSTGRES_USER="${POSTGRES_USER:-postgres}"
POSTGRES_DB="${POSTGRES_DB:-phonestore_db}"
RETENTION_DAYS="${RETENTION_DAYS:-7}"
TS="$(date +%Y%m%d-%H%M%S)"

DB_DIR="$BACKUP_DIR/db"
MINIO_DIR="$BACKUP_DIR/minio"
mkdir -p "$DB_DIR" "$MINIO_DIR"

echo "[$TS] Bắt đầu sao lưu PostgreSQL..."
docker exec phonestore-postgres pg_dump -U "$POSTGRES_USER" -Fc "$POSTGRES_DB" > "$DB_DIR/db-$TS.dump"

echo "[$TS] Bắt đầu sao lưu MinIO..."
if docker ps --format '{{.Names}}' | grep -qx 'phonestore-minio'; then
    docker exec phonestore-minio sh -c 'rm -rf /tmp/minio-backup && mkdir -p /tmp/minio-backup && mc mirror --overwrite /data/phonestore-images /tmp/minio-backup' || true
    docker cp phonestore-minio:/tmp/minio-backup "$MINIO_DIR/images-$TS" 2>/dev/null || true
fi

echo "[$TS] Dọn các bản sao lưu cũ hơn $RETENTION_DAYS ngày..."
find "$DB_DIR" -name 'db-*.dump' -mtime +"$RETENTION_DAYS" -delete
find "$MINIO_DIR" -maxdepth 1 -name 'images-*' -mtime +"$RETENTION_DAYS" -exec rm -rf {} +

echo "[$TS] Sao lưu hoàn tất tại $BACKUP_DIR"
