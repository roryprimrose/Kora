# Read diagrams

Kora can draw some Mermaid diagrams from text in a Markdown answer. It draws them on this PC without downloading anything or sending the diagram to a website.

1. Open **Details** for the answer.
2. Choose the diagram by number, then select **Render selected Mermaid diagram**. Opening the answer or selecting a diagram doesn't draw it.
3. Compare the drawing with the original text below it. The layout may differ from other Mermaid viewers.

To stop, choose **Cancel diagram**. Wait until the render button is available before drawing another diagram. Closing **Details** or losing access to the text also stops the drawing and clears the preview.

## If you can't select a diagram

Kora looks for complete Markdown code blocks labelled `mermaid`. Put the block outside lists and quotes, with no extra options after `mermaid`. Include a closing line of backticks. For example:

````text
```mermaid
flowchart LR
A[Start] --> B[Finish]
```
````

If the document contains more than eight such blocks, Kora doesn't offer any of them. Split the diagrams across shorter documents. The whole document must fit within 256 KiB of UTF-8 text.

## If you see text instead of a drawing

Check the message above the text. Kora shows the original text instead of a partial diagram if it can't draw the whole block. Each diagram can contain up to 32 KiB of UTF-8 text, 500 nodes and 1,000 connections. If it takes more than two seconds to draw or the picture is too large, split it into smaller diagrams.

Kora supports these forms:

- **Flowcharts:** `flowchart TD`, `flowchart TB`, `flowchart LR` or the same directions with `graph`. Use rectangles like `A[Label]`, connections like `-->`, `---` or `-.->`, and optional labels like `A -->|yes| B`.
- **Sequences:** `sequenceDiagram`, `participant` or `actor` with optional `as` labels, and messages like `A->>B: message` or `A-->>B: reply`.
- **Classes:** `classDiagram`, `class Name`, members on separate lines inside braces, associations and labelled inheritance (`<|--` or `--|>`).

Put each statement on a new line or separate statements with semicolons. Start names with an English letter or underscore. Use only those characters and digits, up to 64 characters. Use plain text for labels and members.

Other shapes, nested blocks, chained connections, directives, comments, HTML, entities, click actions, custom styles and plugins aren't supported. A diagram can't run scripts, open links, read files or load images.

## Read the original text

Choose **Original text** (Ctrl+U) to see the complete document. Use **Find** (Ctrl+F) to search the text, not the picture. Where copying is allowed, **Copy original text** copies the whole source and **Copy selection** copies just the text you select. Other apps and clipboard history may have access to what you copy. Drawing a diagram doesn't enable copying from a saved conversation.
