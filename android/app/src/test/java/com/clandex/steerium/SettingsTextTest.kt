package com.clandex.steerium

import org.junit.Assert.assertEquals
import org.junit.Assert.assertNotNull
import org.junit.Assert.assertTrue
import org.junit.Test
import java.io.File

/**
 * Guards the settings panel against unreadable text.
 *
 * The bug this exists for: `view_settings.xml` hardcodes the dark theme's near-white
 * text, and nothing repainted it, so light mode drew white text on a white card.
 * The repaint now maps every XML colour onto a palette role - but a mapping is only
 * as good as its coverage, and the next row added to that layout is exactly where it
 * would silently break again.
 *
 * So rather than testing the mapping against a copy of itself, this reads the real
 * layout file and asserts every text colour in it is accounted for.
 */
class SettingsTextTest {

    /** The layout, found relative to the module directory the tests run from. */
    private fun layout(): File {
        val candidates = listOf(
            File("src/main/res/layout/view_settings.xml"),
            File("app/src/main/res/layout/view_settings.xml")
        )
        return candidates.firstOrNull { it.isFile }
            ?: error("view_settings.xml not found from ${File("").absolutePath}")
    }

    /** Every distinct `android:textColor="#AARRGGBB"` in the layout. */
    private fun xmlTextColours(): Set<Int> {
        val pattern = Regex("""android:textColor="#([0-9A-Fa-f]{8})"""")
        return pattern.findAll(layout().readText())
            .map { it.groupValues[1].toLong(16).toInt() }
            .toSet()
    }

    @Test
    fun `the layout is where the test expects it`() {
        assertTrue(layout().readText().contains("settingsPanel"))
    }

    @Test
    fun `the layout actually hardcodes colours, so this test still has a job`() {
        // If the layout ever moves to theme-aware resources this becomes moot -
        // better to notice that than to keep asserting over an empty set.
        assertTrue("expected hardcoded textColor values", xmlTextColours().isNotEmpty())
    }

    /**
     * The real assertion. Any colour in the layout that SettingsText does not know
     * is a view that will not be repainted, i.e. one that stays dark-theme-coloured
     * in light mode.
     */
    @Test
    fun `every text colour in the layout has a palette role`() {
        val unmapped = xmlTextColours().filter { SettingsText.roleFor(it) == null }

        assertTrue(
            "these textColor values in view_settings.xml have no role in SettingsText, " +
                "so they will not be themed: " +
                unmapped.joinToString { "#%08X".format(it) },
            unmapped.isEmpty()
        )
    }

    /** Nothing declared here should be dead - a stale constant is a mapping that moved. */
    @Test
    fun `every known colour is actually used by the layout`() {
        val inLayout = xmlTextColours()
        val unused = SettingsText.known().filter { it !in inLayout }

        assertTrue(
            "SettingsText maps colours the layout no longer uses: " +
                unused.joinToString { "#%08X".format(it) },
            unused.isEmpty()
        )
    }

    // ------------------------------------------------------------- the palette ----

    @Test
    fun `each role resolves to a colour in both themes`() {
        for (theme in listOf(Settings.THEME_DARK, Settings.THEME_LIGHT)) {
            withTheme(theme) {
                for (role in SettingsText.Role.entries) {
                    assertNotNull("$role in theme $theme", SettingsText.colourFor(role))
                }
            }
        }
    }

    /**
     * The point of the whole exercise: body and hint text must contrast against the
     * panel they sit on, in whichever theme. Checked as a luminance gap rather than
     * a full WCAG ratio - the failure being guarded is "same colour as the
     * background", which a coarse measure catches perfectly well.
     */
    @Test
    fun `body and hint text contrast with the panel in both themes`() {
        for (theme in listOf(Settings.THEME_DARK, Settings.THEME_LIGHT)) {
            withTheme(theme) {
                val panel = luminance(Palette.SURFACE)

                for (role in listOf(SettingsText.Role.BODY, SettingsText.Role.MUTED)) {
                    val gap = Math.abs(luminance(SettingsText.colourFor(role)) - panel)
                    assertTrue(
                        "$role is only $gap from the panel in theme $theme",
                        gap > 0.25
                    )
                }
            }
        }
    }

    /** Light mode must actually be light and dark mode dark, or the rest is moot. */
    @Test
    fun `the two themes really do differ`() {
        var darkPanel = 0.0
        var lightPanel = 0.0

        withTheme(Settings.THEME_DARK) { darkPanel = luminance(Palette.SURFACE) }
        withTheme(Settings.THEME_LIGHT) { lightPanel = luminance(Palette.SURFACE) }

        assertTrue("dark panel should be dark, was $darkPanel", darkPanel < 0.2)
        assertTrue("light panel should be light, was $lightPanel", lightPanel > 0.8)
    }

    @Test
    fun `body text flips between themes rather than staying put`() {
        var dark = 0
        var light = 0
        withTheme(Settings.THEME_DARK) { dark = SettingsText.colourFor(SettingsText.Role.BODY) }
        withTheme(Settings.THEME_LIGHT) { light = SettingsText.colourFor(SettingsText.Role.BODY) }

        assertTrue("body text is the same colour in both themes", dark != light)
    }

    // ----------------------------------------------------------------- helpers ----

    /**
     * Runs [body] with the palette switched to [theme].
     *
     * Palette.apply needs a Context, but applyDark/applyLight are reachable through
     * the same reflection-free route the app uses at startup - so this drives the
     * private switch directly rather than mocking Android.
     */
    private fun withTheme(theme: Int, body: () -> Unit) {
        val method = Palette::class.java.getDeclaredMethod(
            if (theme == Settings.THEME_LIGHT) "applyLight" else "applyDark"
        )
        method.isAccessible = true
        method.invoke(Palette)
        body()
    }

    /** Rough relative luminance, 0..1, from an ARGB int. */
    private fun luminance(argb: Int): Double {
        val r = ((argb shr 16) and 0xFF) / 255.0
        val g = ((argb shr 8) and 0xFF) / 255.0
        val b = (argb and 0xFF) / 255.0
        return 0.2126 * r + 0.7152 * g + 0.0722 * b
    }

    @Test
    fun `luminance helper is sane`() {
        assertEquals(0.0, luminance(0xFF000000.toInt()), 1e-9)
        assertEquals(1.0, luminance(0xFFFFFFFF.toInt()), 1e-9)
    }
}
