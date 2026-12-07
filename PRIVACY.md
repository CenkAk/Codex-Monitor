# Privacy

Kesila Codex Monitor is a local Windows companion maintained by Kesila Studio. OpenAI handles authentication and account information through your installed Codex application. The monitor displays the account rate limits that Codex reports through its App Server.

| Data | Storage and use |
| --- | --- |
| Preferences | The current-user registry stores appearance, display, startup, notification, update and connection preferences, including any executable path you explicitly select. |
| Usage history | A database under `%LOCALAPPDATA%\Kesila\CodexMonitor` stores timestamped quota windows, remaining percentages, deadline and coverage information, and notification deduplication keys. |
| Diagnostics | Local event logs record event codes, timestamps and numeric error codes. An explicit diagnostic export includes a limited set of status and event fields. An explicit history export contains recorded quota observations. Review exports before sharing them. |
| Upgrade backups | Setup copies existing preferences and SQLite files to a dated folder under `Upgrade backups` in the same data directory. Backups can contain older preferences and quota history. |
| Update packages | A downloaded and verified installer can remain in the `Updates` folder in the local data directory. |

The monitor does not collect Codex authentication credentials, prompts or conversation contents. It does not send model requests. A configured update check contacts the release host for signed metadata and downloads an installer only after user action. The release host receives ordinary connection information such as the IP address. The local release uses manual distribution. The monitor sends no analytics or automated diagnostic uploads.

Manage history retention or clear observations from Settings. Alert deduplication keys age out based on their window reset date and survive clearing observations. Clearing observations does not remove older installer backups. Default uninstall preserves settings, usage history and backups. Interactive uninstall offers a separate confirmation to remove them. Staged update packages and user-created exports can be removed separately. See the [distribution guide](DISTRIBUTION.md) for local folders and upgrade recovery.

The Storage page reports local sizes without sending them anywhere. Confirmed backup cleanup leaves the latest two backups and active data in place. Logs keep the current and previous segments.
