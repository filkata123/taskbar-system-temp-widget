# Install to Program Files and start from an elevated logon task

The Widget runs as administrator (its firmware reads need it) and starts at every logon without a UAC prompt, through a Task Scheduler task set to run at the user's logon with highest privileges. The task always runs the copy installed in `C:\Program Files\taskbar-system-temp-widget\`, which only administrators can change. A new build is installed by a script that asks for elevation.

We decided this because a task that silently starts a program as admin turns that program's file into a privilege boundary. If the task pointed at a folder the normal user account can write to (the repo, Downloads, `AppData`), any program running as the user could replace the exe and gain admin rights at the next logon. Running the build straight from the repo would be simpler, so it's the obvious thing for a future reader to "fix". Don't.

## Considered options

- **An elevated helper plus a non-elevated display**, so less code runs as admin. Rejected for a one-user tool: it adds a communication channel and a second process to keep alive, and the strip and the `0x8009` switch both work fine from an elevated process.
- **Run from the repo or a user folder.** Rejected for the reason above.
