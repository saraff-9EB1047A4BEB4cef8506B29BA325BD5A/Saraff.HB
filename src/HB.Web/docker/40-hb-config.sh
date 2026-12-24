#!/bin/sh
set -eu

# Writes the runtime configuration consumed by the SPA (public/config.js is the
# build-time fallback). HB_API_BASE_URL is the browser-facing API URL; leave it
# empty when the API is served under the same origin (e.g. via nginx proxy).
ESCAPED_BASE_URL=$(printf '%s' "${HB_API_BASE_URL:-}" | sed 's/\\/\\\\/g; s/"/\\"/g')
cat > /usr/share/nginx/html/config.js <<EOF
window.__HB_CONFIG__ = { apiBaseUrl: "${ESCAPED_BASE_URL}" };
EOF

API_ORIGIN=""
if [ -n "${HB_API_BASE_URL:-}" ]; then
    case "${HB_API_BASE_URL}" in
        http://*|https://*)
            API_ORIGIN=$(printf '%s' "${HB_API_BASE_URL}" | sed -E 's#^(https?://[^/]+).*#\1#')
            ;;
    esac
fi

CONNECT_SRC="'self'"
if [ -n "${API_ORIGIN}" ]; then
    CONNECT_SRC="'self' ${API_ORIGIN}"
fi

mkdir -p /etc/nginx/snippets
if [ -n "${HB_API_UPSTREAM:-}" ]; then
    case "${HB_API_UPSTREAM}" in
        http://*|https://*) ;;
        *)
            echo "HB_API_UPSTREAM must start with http:// or https://" >&2
            exit 1
            ;;
    esac
    API_UPSTREAM=$(printf '%s' "${HB_API_UPSTREAM}" | sed 's#/*$##')
    cat > /etc/nginx/snippets/hb-api-proxy.conf <<EOF
location /api/ {
    proxy_pass ${API_UPSTREAM};
    proxy_http_version 1.1;
    proxy_set_header Host \$proxy_host;
    proxy_set_header X-Real-IP \$remote_addr;
    proxy_set_header X-Forwarded-For \$proxy_add_x_forwarded_for;
    proxy_set_header X-Forwarded-Proto \$scheme;
    proxy_set_header X-Forwarded-Host \$host;
    proxy_connect_timeout 10s;
    proxy_read_timeout 120s;
}
EOF
else
    : > /etc/nginx/snippets/hb-api-proxy.conf
fi
cat > /etc/nginx/snippets/hb-security-headers.conf <<EOF
add_header X-Content-Type-Options "nosniff" always;
add_header Referrer-Policy "no-referrer" always;
add_header X-Frame-Options "DENY" always;
add_header Content-Security-Policy "default-src 'self'; script-src 'self'; style-src 'self' 'unsafe-inline'; img-src 'self' data:; font-src 'self' data:; connect-src ${CONNECT_SRC}; frame-ancestors 'none'; base-uri 'self'; form-action 'self'" always;
EOF
