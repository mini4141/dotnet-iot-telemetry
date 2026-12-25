#!/bin/sh
# The first start creates the admin account. All others are written by the API.
set -e
accounts=/mosquitto/data/accounts.json
[ -s "$accounts" ] || mosquitto_ctrl dynsec init "$accounts" admin "$MQTT_ADMIN_PASSWORD" > /dev/null
chmod 0700 "$accounts"
[ "$(id -u)" != 0 ] || chown -R mosquitto:mosquitto /mosquitto/data
exec mosquitto -c /config/mosquitto.conf
