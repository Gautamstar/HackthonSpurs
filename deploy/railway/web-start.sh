#!/bin/sh
set -eu
# Resolve the API lazily, including new addresses after a backend rollout.
resolver=$(awk '$1=="nameserver" { if (index($2,":")) printf "[%s] ",$2; else printf "%s ",$2 }' /etc/resolv.conf)
test -n "$resolver"
sed "s|RAILWAY_RESOLVERS|$resolver|" /etc/nginx/nginx.conf > /tmp/railway-nginx.conf
exec nginx -c /tmp/railway-nginx.conf -g 'daemon off;'
