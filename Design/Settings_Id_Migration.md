# Settings ID migration

The [configuration contract](User_Configuration.md#searchable-settings-in-the-workbench) defines the current
Settings namespace. This historical table records the earlier namespace rename, including removed
compatibility aliases. Old IDs no longer navigate or execute commands; this is
not an alias registry. Preference files and stored value formats are unchanged.

Current visual rows now expose one ID each. Automatic listening uses
`settings.speech-audio.input.automatic-listening`; paired routing times use
`settings.speech-audio.input.voice-routing-times`; paired inactivity limits use
`settings.sessions.retention.inactive-sessions`. Independent inputs have their
own rows. Older public UI IDs are not retained as aliases. This is not a storage
migration: command input identifiers, profile keys and audit identities retain
their own contracts, including command IDs that no longer identify a UI row.

| Previous ID or alias | ID after the historical namespace rename |
| --- | --- |
| `startup.logon` | `settings.appearance.startup.autostart` |
| `startup.presentation` | `settings.appearance.startup.presentation` |
| `appearance.theme` | `settings.appearance.theme-and-reading.theme` |
| `appearance.reader-text-scale` | `settings.appearance.theme-and-reading.reader-text-scale` |
| `appearance.reduced-motion` | `settings.appearance.theme-and-reading.reduced-motion` |
| `response-window.always-show` | `settings.appearance.response-window.always-show` |
| `appearance.response-timeout` | `settings.appearance.response-window.response-timeout` |
| `response-window.topmost` | `settings.appearance.response-window.topmost` |
| `appearance.conversation-on-right` | `settings.appearance.response-window.conversation-on-right` |
| `appearance.presence.show` | `settings.appearance.presence.show` |
| `appearance.native-presence-renderer` | `settings.appearance.presence.native-presence-renderer` |
| `appearance.presence-timeout` | `settings.appearance.presence.presence-timeout` |
| `appearance.presence-size` | `settings.appearance.presence.presence-size` |
| `appearance.dot-size` | `settings.appearance.presence.dot-size` |
| `appearance.dot-density` | `settings.appearance.presence.dot-density` |
| `appearance.movement-speed` | `settings.appearance.presence.movement-speed` |
| `appearance.speech-scaling` | `settings.appearance.presence.speech-scaling` |
| `appearance.speech-scale-amount` | `settings.appearance.presence.speech-scale-amount` |
| `assistant.name` | `settings.speech-audio.input.name` |
| `speech.input-device` | `settings.speech-audio.input.device` |
| `speech.listening-permission` | `settings.speech-audio.input.listening-permission` |
| `speech.foreground-ptt` | `settings.speech-audio.input.foreground-ptt` |
| `speech.global-ptt` | `settings.speech-audio.input.global-ptt` |
| `speech.conversational-replies` | `settings.speech-audio.input.conversational-replies` |
| `conversations.submission-defaults` | `settings.speech-audio.input.submission-defaults` |
| `speech.routing-advice` | `settings.speech-audio.input.routing-advice` |
| `voice.destination.continue-last-chat` | `settings.speech-audio.input.continue-last-chat` |
| `voice.destination.new-chat-after` | `settings.speech-audio.input.new-chat-after` |
| `voice.destination.one-off` | `settings.speech-audio.input.one-off` |
| `voice.command-start-wait` | `settings.speech-audio.input.command-start-wait` |
| `voice.reply-start-wait` | `settings.speech-audio.input.reply-start-wait` |
| `voice.trailing-silence` | `settings.speech-audio.input.trailing-silence` |
| `voice.maximum-capture` | `settings.speech-audio.input.maximum-capture` |
| `speech.wake-word` | `settings.speech-audio.input.wake-word` |
| `speech.input` | `settings.speech-audio.input.components` |
| `speech.input.profile` | `settings.speech-audio.input.profile` |
| `speech.input.resource` | `settings.speech-audio.input.resource` |
| `speech.input.residency` | `settings.speech-audio.input.residency` |
| `notices.quiet-hours` | `settings.speech-audio.quiet-hours.quiet-hours` |
| `speech.setup-comparison` | `settings.speech-audio.setup.setup-comparison` |
| `speech.provider` | `settings.speech-audio.setup.provider` |
| `speech.voice` | `settings.speech-audio.output.voice` |
| `speech.summary-sentences` | `settings.speech-audio.output.summary-sentences` |
| `speech.summary-words` | `settings.speech-audio.output.summary-words` |
| `speech.output-device` | `settings.speech-audio.output.device` |
| `speech.playback-volume` | `settings.speech-audio.output.playback-volume` |
| `speech.windows-rate` | `settings.speech-audio.output.windows-rate` |
| `responses.detail-presentation` | `settings.responses.presentation.detail-presentation` |
| `responses.markdown-display` | `settings.responses.presentation.markdown-display` |
| `display.speech-text` | `settings.responses.presentation.speech-text` |
| `display.speech-text-placement` | `settings.responses.presentation.speech-text-placement` |
| `display.speech-text-dismissal-delay` | `settings.responses.presentation.speech-text-dismissal-delay` |
| `display.speech-text-word-emphasis` | `settings.responses.presentation.speech-text-word-emphasis` |
| `display.speech-text-pin` | `settings.responses.presentation.speech-text-pin` |
| `display.speech-text-screen` | `settings.responses.presentation.speech-text-screen` |
| `responses.default-mode` | `settings.responses.output.default-mode` |
| `responses.queue-mode` | `settings.responses.output.queue-mode` |
| `responses.task-mode` | `settings.responses.output.task-mode` |
| `responses.muted-output-fallback` | `settings.responses.output.muted-output-fallback` |
| `conversations.execution-maximum` | `settings.responses.execution.execution-maximum` |
| `sessions.permission-default` | `settings.sessions.permissions.permission-default` |
| `work.active-deadline-minutes` | `settings.sessions.execution.active-deadline-minutes` |
| `sessions.archive-after-days` | `settings.sessions.retention.archive-after-days` |
| `sessions.delete-after-days` | `settings.sessions.retention.delete-after-days` |
| `logging.sqlite-diagnostic-retention-days` | `settings.logging.diagnostics.sqlite-diagnostic-retention-days` |
| `logging.audit-retention-days` | `settings.logging.security-audit.audit-retention-days` |
| `calls.activity-source` | `settings.calls.detection.activity-source` |
| `calls.manual-mode` | `settings.calls.detection.manual-mode` |
| `calls.quiet` | `settings.calls.output.quiet` |
| `calls.feedback-mode` | `settings.calls.output.feedback-mode` |
| `calls.voice-activation` | `settings.calls.input.voice-activation` |
| `calls.voice-activation-voice-enablement` | `settings.calls.input.voice-activation-voice-enablement` |
| `calls.spoken-approvals` | `settings.calls.input.spoken-approvals` |
| `calls.spoken-always-approvals` | `settings.calls.input.spoken-always-approvals` |
| `models.local-enabled` | `settings.models.local-enabled` |
| `models.reply-size.on-device` | `settings.models.on-device-reply-size` |
| `models.hosted-enabled` | `settings.models.hosted-enabled` |
| `models.reply-size.claude` | `settings.models.claude-reply-size` |
| `providers.default-mode` | `settings.providers.default-mode` |
| `providers.app.default-service` | `settings.providers.default-service` |
| `providers.app.profile` | `settings.providers.profile` |
| `providers.app.model` | `settings.providers.model` |
| `providers.app.reasoning` | `settings.providers.reasoning` |
| `providers.app.context` | `settings.providers.context` |
| `setup.readiness` | `settings.readiness` |
| `application.maintenance` | `settings.maintenance` |
| `responses.always-visible` | `settings.appearance.response-window.always-show` |
| `responses.topmost` | `settings.appearance.response-window.topmost` |
| `appearance.presence-display` | `settings.appearance.presence.show` |
| `audio.input-device` | `settings.speech-audio.input.device` |
| `speech.input-profile` | `settings.speech-audio.input.profile` |
| `speech.components` | `settings.speech-audio.input.components` |
| `audio.output-device` | `settings.speech-audio.output.device` |
| `speech.captions` | `settings.responses.presentation.speech-text` |
| `sessions.execution-maximum` | `settings.responses.execution.execution-maximum` |
| `sessions.retention` | `settings.sessions.retention.archive-after-days` |
| `logging.diagnostic-retention-days` | `settings.logging.diagnostics.sqlite-diagnostic-retention-days` |
| `calls.detection` | `settings.calls.detection.activity-source` |
| `calls.feedback` | `settings.calls.output.feedback-mode` |
| `providers.app.service` | `settings.providers.default-service` |
| `providers.app.local-only` | `settings.providers.default-mode` |
| `providers.app.suggestion` | `settings.providers.suggestion` |
| `providers.app.models` | `settings.providers.models` |
| `response-window.escape-hides` | `settings.appearance.response-window.escape-hides` |
