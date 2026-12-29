#!/usr/bin/env bash
# Run from the solution root after a Release build. No existing SSH config or keys.
set -euo pipefail
umask 077
fixture=$(mktemp -d "$HOME/.remotegit-test.XXXXXXXX")
server=
cleanup() {
    if [[ -n "$server" ]]; then
        kill "$server" 2>/dev/null || true
        wait "$server" || true
    fi
    rm -rf -- "$fixture"
}
trap cleanup EXIT
port=$(python3 -c 'import socket; s = socket.socket(); s.bind(("127.0.0.1", 0)); print(s.getsockname()[1])')
ssh-keygen -q -t ed25519 -N '' -f "$fixture/host"
ssh-keygen -q -t ed25519 -N '' -f "$fixture/client"
cat > "$fixture/sshd_config" <<CONFIG
ListenAddress 127.0.0.1
Port $port
HostKey $fixture/host
PidFile $fixture/sshd.pid
AuthorizedKeysFile $fixture/client.pub
AllowUsers $(id -un)
AuthenticationMethods publickey
PasswordAuthentication no
KbdInteractiveAuthentication no
DisableForwarding yes
PermitTTY no
PermitUserRC no
CONFIG
printf '[127.0.0.1]:%s ' "$port" > "$fixture/known_hosts"
cat "$fixture/host.pub" >> "$fixture/known_hosts"
cat > "$fixture/config" <<CONFIG
Host unknown
    UserKnownHostsFile /dev/null
Host offline
    ProxyCommand /bin/false
Host denied
    IdentityFile none
Host *
    HostName 127.0.0.1
    Port $port
    User $(id -un)
    IdentityAgent none
    IdentitiesOnly yes
    GlobalKnownHostsFile /dev/null
    UserKnownHostsFile $fixture/known_hosts
Host good second unknown
    IdentityFile $fixture/client
CONFIG
/usr/sbin/sshd -D -e -f "$fixture/sshd_config" 2>"$fixture/server.log" &
server=$!
for attempt in {1..50}; do
    if ! kill -0 "$server"; then cat "$fixture/server.log"; exit 1; fi
    if [[ -s "$fixture/sshd.pid" ]]; then break; fi
    sleep 0.1
done
export REMOTEGIT_TEST_CONFIG="$fixture/config"
dotnet test -c Release --no-build --filter 'Category=SshIntegration' || { tail -15 "$fixture/server.log"; exit 1; }
