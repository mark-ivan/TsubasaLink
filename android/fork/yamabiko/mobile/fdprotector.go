// SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0

package mobile

import "github.com/AFK-in-RL/tsubasa/relay"

// FdProtector exempts a file descriptor from the system-wide VPN: the host
// implements it with whatever its platform offers. Android is
// VpnService.protect(fd) — without it the wire's own packets to the server
// loop back into the tunnel. Hosts that need no exemption leave it unset.
type FdProtector interface {
	Protect(fd int)
}

var fdProtector FdProtector

// SetFdProtector registers (or with nil, clears) the host's fd protector.
// Android calls it before StartTunnel, with the VPN service's protect.
func SetFdProtector(p FdProtector) {
	fdProtector = p
	if p == nil {
		relay.SocketGuard = nil
		return
	}
	relay.SocketGuard = p.Protect
}
