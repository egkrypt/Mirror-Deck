import org.gradle.api.GradleException

plugins {
    alias(libs.plugins.android.application)
    alias(libs.plugins.kotlin.android)
    alias(libs.plugins.kotlin.compose)
    alias(libs.plugins.kotlin.serialization)
}

val generatedAssetsDir = layout.buildDirectory.dir("generated/mirrordeckAssets")
val vrProfilesSourceDir = rootProject.file("../MirrorDeck.Core/Profiles")

val syncVrProfiles by tasks.registering(Copy::class) {
    from(vrProfilesSourceDir) {
        include("*.json")
    }
    into(generatedAssetsDir.map { it.dir("profiles") })
    doLast {
        val copied = generatedAssetsDir.get().dir("profiles").asFile.listFiles { f -> f.extension == "json" }?.size ?: 0
        if (copied < 11) {
            throw GradleException("Expected at least 11 shared VR profiles from ${vrProfilesSourceDir.absolutePath}, found $copied")
        }
    }
}

val requestedAbi = providers.gradleProperty("mirrordeckAbi").orNull?.trim()?.takeIf { it.isNotEmpty() }

android {
    namespace = "com.krypttechnologies.mirrordeck.tv"
    compileSdk = 34
    ndkVersion = "27.2.12479018"

    defaultConfig {
        applicationId = "com.krypttechnologies.mirrordeck.tv"
        minSdk = 26
        targetSdk = 34
        versionCode = 1020002
        versionName = "1.2.0-beta.2"

        externalNativeBuild {
            cmake {
                cppFlags += listOf("-std=c++20", "-Wall", "-Wextra")
            }
        }
    }

    buildTypes {
        debug {
            ndk {
                if (requestedAbi != null) {
                    abiFilters += requestedAbi
                } else {
                    abiFilters += listOf("armeabi-v7a", "arm64-v8a", "x86_64")
                }
            }
        }
        release {
            isMinifyEnabled = false
            proguardFiles(
                getDefaultProguardFile("proguard-android-optimize.txt"),
                "proguard-rules.pro"
            )
            ndk {
                if (requestedAbi != null) {
                    abiFilters += requestedAbi
                } else {
                    abiFilters += listOf("armeabi-v7a", "arm64-v8a")
                }
            }
        }
    }

    sourceSets {
        getByName("main") {
            assets.srcDir(generatedAssetsDir)
        }
    }

    externalNativeBuild {
        cmake {
            path = file("src/main/cpp/CMakeLists.txt")
            version = "3.22.1"
        }
    }

    buildFeatures {
        compose = true
        buildConfig = true
    }

    compileOptions {
        sourceCompatibility = JavaVersion.VERSION_17
        targetCompatibility = JavaVersion.VERSION_17
    }

    kotlinOptions {
        jvmTarget = "17"
    }

    packaging {
        resources {
            excludes += "/META-INF/{AL2.0,LGPL2.1}"
        }
    }

    testOptions {
        unitTests.all {
            it.useJUnitPlatform()
        }
    }

    lint {
        abortOnError = true
        warningsAsErrors = false
        disable += listOf("AndroidGradlePluginVersion", "GradleDependency")
    }
}

tasks.named("preBuild") {
    dependsOn(syncVrProfiles)
}

dependencies {
    implementation(libs.androidx.core.ktx)
    implementation(libs.androidx.activity.compose)
    implementation(libs.androidx.lifecycle.runtime.ktx)
    implementation(platform(libs.androidx.compose.bom))
    implementation(libs.androidx.compose.ui)
    implementation(libs.androidx.compose.ui.graphics)
    implementation(libs.androidx.compose.ui.tooling.preview)
    implementation(libs.androidx.compose.foundation)
    implementation(libs.androidx.compose.material3)
    implementation(libs.androidx.tv.material)
    implementation(libs.kotlinx.coroutines.android)
    implementation(libs.kotlinx.serialization.json)

    testImplementation(libs.junit5.api)
    testImplementation(libs.junit5.params)
    testImplementation(libs.kotlinx.coroutines.test)
    testRuntimeOnly(libs.junit5.engine)
    testRuntimeOnly(libs.junit.platform.launcher)
}
