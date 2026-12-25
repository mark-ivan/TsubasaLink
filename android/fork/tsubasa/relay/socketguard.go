// SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0

package relay

import "net"

// SocketGuard, when set, sees each UDP socket's file descriptor right
// after the socket is created. Hosts that route every packet through a
// system-wide VPN (Android's VpnService) use it to exempt the tunnel's own
// wire from the VPN's routes — without that, the wire's packets to the
// server loop back into the tunnel and never leave the phone. It is nil on
// hosts that need no such exemption, and nothing else changes.
//
// The guard reads the descriptor through RawControl: unlike File(), it does
// not put the connection into blocking mode, so SetReadDeadline keeps
// working (carry/explore/hub rely on deadlines).
//
// TsubasaLink patch for Android; not upstream.
var SocketGuard func(fd int)

// guardUDP hands a freshly created UDP socket to SocketGuard.
func guardUDP(c *net.UDPConn) {
	if SocketGuard == nil || c == nil {
		return
	}
	if rc, err := c.SyscallConn(); err == nil {
		_ = rc.Control(func(fd uintptr) {
			SocketGuard(int(fd))
		})
	}
}
