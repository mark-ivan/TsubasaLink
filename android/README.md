# TsubasaLink Android

System-wide tsubasa VPN for Android phones and tablets (arm64 / arm), built on
the official yamabiko core through its `mobile` package and a small patch.

## Layout

```
android/
  fork/tsubasa     upstream tsubasa + the SocketGuard patch (see below)
  fork/yamabiko    upstream yamabiko + mobile/fdprotector.go (host fd hook)
  app/             Kotlin Android Studio project (Gradle)
```

## The one patch, and why

Android's VpnService routes **every** packet through the tunnel's adapter —
including the tunnel's own wire to the server, which would loop forever.
The fix is `VpnService.protect(fd)` on each UDP socket the core opens.
Upstream has no hook for that (iOS does not need one), so the fork adds:

- `tsubasa/relay/socketguard.go` — `SocketGuard func(fd int)`, called right
  after each client-side `ListenUDP`/`DialUDP` via `SyscallConn().Control`
  (not `File()`, which would break the deadlines the relay relies on).
  Four call sites carry the one-line guard.
- `yamabiko/mobile/fdprotector.go` — gomobile-bindable `SetFdProtector`
  the service calls before `StartTunnel`.
- `yamabiko/go.mod` — `replace` to the patched local tsubasa.

Everything else is upstream, unmodified (relay tests pass on the fork).

## Build

Needs JDK 17+, Go 1.27.3+, Android SDK (34) + NDK, and Gradle 8.9.

```bash
# 1. the core, bound for Android (from android/fork/yamabiko)
gomobile bind -target=android -androidapi 26 \
    -o ../../app/app/libs/yamabiko.aar ./mobile

# 2. the app (from android/app)
gradle assembleRelease
```

The release APK is signed with `android/app/tsubasalink.keystore`
(password `tsubasalink`).

## Notes

- v1 routes everything through the tunnel; the "domestic direct" split of the
  Windows client is not implemented on Android yet.
- IPv6 is routed into the tunnel and refused there on purpose (the core has
  no v6 address), so no traffic leaks outside the VPN.
- Key derivation (64 MiB) runs in the activity; the service only primes the
  derived keys, as upstream's `DeriveKeys`/`PrimeKeys` design intends.
