package com.clandex.steerium

/**
 * Maps the literal text colours in `view_settings.xml` onto palette roles.
 *
 * Android layout attributes cannot reference a palette that is swapped at runtime,
 * so the settings XML has to name concrete colours - and the ones it names are the
 * dark theme's. Left alone, every one of them stays near-white in light mode, on a
 * panel whose background *does* follow the palette. That is what made the settings
 * screen unreadable in light mode: white text on a white card.
 *
 * Keeping the mapping here rather than as a chain of `findViewById` calls means new
 * rows in that layout are themed automatically, and - because this is plain Kotlin
 * with no Android types - that a test can read the layout file and assert every
 * colour in it is actually covered. Which is the failure this is guarding: not a
 * wrong mapping, but a missing one.
 */
object SettingsText {

    /** The palette role a given XML colour stands for. */
    enum class Role { BODY, MUTED, TITLE, CONFIRM }

    /** Primary label text. */
    const val XML_BODY = 0xFFE8ECF1.toInt()

    /** Secondary hint text under a label. */
    const val XML_MUTED = 0xFF8E97A3.toInt()

    /** The "SETTINGS" heading. */
    const val XML_TITLE = 0xFFC79BFF.toInt()

    /** The Close button at the bottom of the panel. */
    const val XML_CONFIRM = 0xFF3FD463.toInt()

    private val roles = mapOf(
        XML_BODY to Role.BODY,
        XML_MUTED to Role.MUTED,
        XML_TITLE to Role.TITLE,
        XML_CONFIRM to Role.CONFIRM
    )

    /** The role for an XML colour, or null if the layout uses one nothing maps. */
    fun roleFor(xmlColour: Int): Role? = roles[xmlColour]

    /** The colour to actually paint, read from the palette as it stands right now. */
    fun colourFor(role: Role): Int = when (role) {
        Role.BODY -> Palette.TEXT
        Role.MUTED -> Palette.TEXT_MUTED
        Role.TITLE -> Palette.VIOLET
        Role.CONFIRM -> Palette.CYAN
    }

    /** Every colour this knows how to theme. For the coverage test. */
    fun known(): Set<Int> = roles.keys
}
