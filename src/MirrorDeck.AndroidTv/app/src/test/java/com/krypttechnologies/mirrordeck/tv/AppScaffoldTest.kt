package com.krypttechnologies.mirrordeck.tv

import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Assertions.assertTrue
import org.junit.jupiter.api.Test
import java.io.File

class AppScaffoldTest {

    @Test
    fun `version metadata matches 1_2_0_beta_2`() {
        assertEquals("com.krypttechnologies.mirrordeck.tv", BuildConfig.APPLICATION_ID)
        assertEquals("1.2.0-beta.2", BuildConfig.VERSION_NAME)
        assertEquals(1020002, BuildConfig.VERSION_CODE)
    }

    @Test
    fun `all 11 shared VR profiles are present in MirrorDeck Core Profiles`() {
        val candidates = listOf(
            File("../MirrorDeck.Core/Profiles"),
            File("../../MirrorDeck.Core/Profiles"),
            File("src/MirrorDeck.Core/Profiles")
        )
        val profilesDir = candidates.firstOrNull { it.isDirectory }
            ?: error("Could not locate MirrorDeck.Core/Profiles from ${File(".").absolutePath}")

        val jsonFiles = profilesDir.listFiles { f -> f.isFile && f.extension == "json" }?.map { it.name }.orEmpty()
        assertEquals(11, jsonFiles.size, "Expected 11 VR profiles, found: $jsonFiles")
        assertTrue(jsonFiles.contains("quest-3.json"))
        assertTrue(jsonFiles.contains("pico-4.json"))
    }
}
