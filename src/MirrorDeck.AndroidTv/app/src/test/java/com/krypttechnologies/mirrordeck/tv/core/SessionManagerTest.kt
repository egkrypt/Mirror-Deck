package com.krypttechnologies.mirrordeck.tv.core

import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Assertions.assertFalse
import org.junit.jupiter.api.Assertions.assertNotNull
import org.junit.jupiter.api.Assertions.assertNull
import org.junit.jupiter.api.Assertions.assertTrue
import org.junit.jupiter.api.Test
import java.util.concurrent.CountDownLatch
import java.util.concurrent.Executors
import java.util.concurrent.atomic.AtomicInteger

class SessionManagerTest {

    @Test
    fun `32 concurrent threads trying same device yield exactly one active session`() {
        val manager = SessionManager()
        val pool = Executors.newFixedThreadPool(8)
        val latch = CountDownLatch(1)
        val started = AtomicInteger(0)
        val futures = (0 until 32).map {
            pool.submit {
                latch.await()
                val session = manager.tryStart("SER-SAME-123", SessionKind.ANDROID_WIFI, "Phone")
                if (session != null) started.incrementAndGet()
            }
        }
        latch.countDown()
        futures.forEach { it.get() }
        pool.shutdown()

        assertEquals(1, started.get())
        assertEquals(1, manager.count)
    }

    @Test
    fun `allows concurrent AirPlay Android VR and PC sessions while rejecting second AirPlay`() {
        val manager = SessionManager()
        val airplay = manager.tryStart("aa:bb:cc:dd:ee:01", SessionKind.AIRPLAY, "iPhone 16")
        assertNotNull(airplay)
        assertNull(manager.tryStart("aa:bb:cc:dd:ee:02", SessionKind.AIRPLAY_AUDIO, "iPad"))

        val android = manager.tryStart("192.168.1.50:5555", SessionKind.ANDROID_WIFI, "Galaxy")
        val vr = manager.tryStart("quest-serial-1", SessionKind.VR_HEADSET, "Meta Quest 3")
        val pc = manager.tryStart("pc-host-1", SessionKind.PC_WEBRTC, "Windows PC")

        assertNotNull(android)
        assertNotNull(vr)
        assertNotNull(pc)
        assertEquals(4, manager.count)

        assertTrue(airplay!!.markConnected())
        assertTrue(airplay.rotated(90))
        assertTrue(airplay.recordingChanged(true))
        assertEquals(RecordingState.ACTIVE, manager.get(airplay.runId)?.recording)

        // Old runId rejected after end + reconnect on same deviceId
        val oldRun = airplay.runId
        assertTrue(airplay.end())
        assertFalse(manager.isCurrentRun("aa:bb:cc:dd:ee:01", oldRun))

        val secondAirPlay = manager.tryStart("aa:bb:cc:dd:ee:02", SessionKind.AIRPLAY, "iPad Pro")
        assertNotNull(secondAirPlay)
        assertEquals(4, manager.endAll().size)
        assertEquals(0, manager.count)
    }
}
