# Presence states

Kora's presence is the group of dots near the bottom-right of the screen
([Kora's presence](windows-and-tray.md#koras-presence)). Each state has its
own colour and movement speed. These still pictures show the colours; in Kora
the dots also drift. With a light app theme the dots are drawn darker so they
stay visible, and these pictures switch to match.

**Information** - pale blue, drifting slowly. Kora is ready or is showing a result.

![Kora presence in the information state: pale blue dots](images/presence-information.png)

**Listening** - teal, moving steadily while Kora hears you.

![Kora presence in the listening state: teal dots](images/presence-listening.png)

**Calculating** - violet, moving quickly while Kora works on your request.

![Kora presence in the calculating state: violet dots](images/presence-calculating.png)

**Waiting** - amber, moving slowly while Kora waits for your review or answer.

![Kora presence in the waiting state: amber dots](images/presence-waiting.png)

**Executing** - blue, moving fastest while an action runs.

![Kora presence in the executing state: blue dots](images/presence-executing.png)

**Success** - green, almost still after work finishes successfully.

![Kora presence in the success state: green dots](images/presence-success.png)

**Failure** - coral, drifting slowly until you review the failure.

![Kora presence in the failure state: coral dots](images/presence-failure.png)

Reduced motion stops the drift but keeps each colour. Screen readers announce
the state name instead; see [presence accessibility](presence-accessibility.md).
