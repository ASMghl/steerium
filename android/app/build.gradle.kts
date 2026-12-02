import java.util.Properties

plugins {
    id("com.android.application")
    id("org.jetbrains.kotlin.android")
}

/*
 * Release signing, read from android/keystore.properties, which is deliberately
 * NOT in the repository - a signing key is the one secret that cannot be rotated
 * after publication. Losing it means you can never ship an update to an existing
 * Play or Galaxy Store listing again; leaking it means someone else can ship one
 * that users' phones will accept as genuine.
 *
 * See docs/RELEASING.md for how to create the keystore and what to back up.
 * With no keystore.properties present, debug builds and unit tests still work
 * exactly as before - only assembleRelease is affected.
 */
val keystorePropertiesFile = rootProject.file("keystore.properties")
val keystoreProperties = Properties().apply {
    if (keystorePropertiesFile.exists()) {
        keystorePropertiesFile.inputStream().use { load(it) }
    }
}
val hasReleaseKeystore = keystoreProperties.getProperty("storeFile") != null

android {
    namespace = "com.clandex.steerium"
    compileSdk = 35

    defaultConfig {
        applicationId = "com.clandex.steerium"
        minSdk = 26
        targetSdk = 35

        // versionCode must increase on every store upload and can never be reused;
        // versionName is the human-facing string. See docs/RELEASING.md.
        versionCode = 1
        versionName = "1.0.0"
    }

    signingConfigs {
        if (hasReleaseKeystore) {
            create("release") {
                storeFile = rootProject.file(keystoreProperties.getProperty("storeFile"))
                storePassword = keystoreProperties.getProperty("storePassword")
                keyAlias = keystoreProperties.getProperty("keyAlias")
                keyPassword = keystoreProperties.getProperty("keyPassword")
            }
        }
    }

    buildTypes {
        release {
            // R8 is deliberately off. The app is small enough that shrinking buys
            // little, and a mis-shrunk build fails at runtime rather than at build
            // time - on a control path that is holding a moving vehicle's steering
            // in a game. Turning it on is a real option, but only together with a
            // full on-device pass of every screen; see docs/RELEASING.md.
            isMinifyEnabled = false
            proguardFiles(
                getDefaultProguardFile("proguard-android-optimize.txt"),
                "proguard-rules.pro"
            )

            if (hasReleaseKeystore) {
                signingConfig = signingConfigs.getByName("release")
            }
        }
    }

    compileOptions {
        sourceCompatibility = JavaVersion.VERSION_17
        targetCompatibility = JavaVersion.VERSION_17
    }

    kotlinOptions {
        jvmTarget = "17"
    }
}

/*
 * Frame.kt is a hand-written mirror of Frame.cs on the PC, and nothing about the
 * two files makes them drift loudly - a transposed offset would just produce a
 * steering axis that reads wrong. The golden-vector test needs somewhere to run,
 * hence a JVM test source set; Frame.kt has no Android dependencies, so plain
 * JUnit on the desktop JVM is enough.
 */
dependencies {
    testImplementation("junit:junit:4.13.2")
}
