package com.krypttechnologies.mirrordeck.tv.pccast

import com.krypttechnologies.mirrordeck.tv.network.NetworkClassifier

/**
 * Strips STUN/TURN/reflexive and public IP ICE candidates from WebRTC SDP payloads,
 * enforcing strict RFC 1918 LAN host-candidate operation.
 */
object LanSdpFilter {
    private val CANDIDATE_REGEX = Regex(
        """^a=candidate:\S+\s+\d+\s+(?:udp|tcp)\s+\d+\s+(\S+)\s+\d+\s+typ\s+(\S+).*""",
        RegexOption.IGNORE_CASE
    )

    fun filterLanHostCandidatesOnly(sdp: String): String {
        if (sdp.isBlank()) return sdp
        val out = StringBuilder(sdp.length)
        for (line in sdp.split("\r\n", "\n")) {
            val trimmed = line.trim()
            if (trimmed.isEmpty()) continue
            if (trimmed.startsWith("a=candidate:", ignoreCase = true)) {
                val m = CANDIDATE_REGEX.matchEntire(trimmed) ?: continue
                val addr = m.groupValues[1]
                val typ = m.groupValues[2].lowercase()
                if (typ != "host") continue
                if (!NetworkClassifier.isPrivateRfc1918Ipv4(addr) && addr != "127.0.0.1") continue
            }
            out.append(trimmed).append("\r\n")
        }
        return out.toString()
    }
}
