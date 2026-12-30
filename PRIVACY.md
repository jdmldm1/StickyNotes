# Privacy

StickyNotes++ is a desktop app that keeps your notes on your own PC. It has no account with the
developer, no telemetry, analytics or advertising, and sends nothing to the developer.

## What stays on your PC

- Notes, checklists, tags and attachments, in a SQLite database and attachment folder under
  `%APPDATA%\StickyNotesPlus` (or the folder you choose in settings).
- Text recognised in image attachments (OCR) and speech dictation are processed on the PC by Windows.

## Optional features that use the network

Each is off until you use it.

- **AI summarise and format** sends the note you pick to the Ollama server set in settings
  (`http://localhost:11434` by default). If you point it at another machine, the note goes there.
- **Teams meeting notes** signs in to your Microsoft work, school or government account through the
  Microsoft identity platform, using the app registration (client ID) you configure. It requests
  `User.Read`, `Calendars.Read` and `offline_access`, and reads only your upcoming calendar events
  (subject, time, organizer, attendees, location and join link) to start meeting notes. Sign-in tokens
  are kept in memory and discarded when the app closes. Microsoft handles that data under its own
  privacy statement.
- **Sync vault to OneDrive** copies your notes as Markdown files into a OneDrive folder on the PC. The
  OneDrive client then uploads them under your OneDrive account's terms.

Nothing else is sent to third parties.
