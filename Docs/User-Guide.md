# AI StoryBuilders user guide

AI StoryBuilders helps you plan and write a novel with an AI model. You keep the story's characters, locations and timelines in one place, and the AI uses them to write sections that stay consistent with your story. You can also add your own reference notes, chat with your story, and turn it into pictures, an audiobook or a video.

There are two versions with the same screens:

- **Browser version**: runs in your web browser at `<online-app-url>`. Nothing to install.
- **Windows version**: a desktop app for Windows, from `<store-or-download-link>`.

The screenshots in this guide come from the browser version. Where the two versions behave differently, the guide says so.

## Before you start

You need:

| What | Details |
|---|---|
| An AI provider | An account and API key with [Blazor DataExchange](#blazor-dataexchange-token) (prepaid credits for OpenAI, Anthropic and Google models through one key), [OpenAI](https://platform.openai.com/api-keys), [Azure OpenAI](#azure-openai-key), [Anthropic](https://platform.claude.com/keys/api-keys) or [Google AI](https://aistudio.google.com/apikey). Or a computer that runs [Ollama](https://ollama.com/download), which needs no key. [Get an API key](#get-an-api-key) has the steps for each. |
| A capable model | The app tests each model before you can use it. The model must be able to call tools and return structured answers. Small or older models may fail the test. |
| For Azure OpenAI | Your endpoint URL (`https://<resource>.openai.azure.com/`) and your model deployment name. [Where to find them](#azure-openai-key). |
| For Ollama | The endpoint URL of the computer that runs Ollama (`http://<ollama-host>:11434/`). [How to set it up](#ollama-setup). |
| Optional: pictures, voices and video | An API key from [Google AI](https://aistudio.google.com/apikey) (images, voices and motion clips), [OpenAI](https://platform.openai.com/api-keys) (images) or [ElevenLabs](https://elevenlabs.io/app/developers/api-keys) (voices). Each company charges you directly. |
| Browser version | A current desktop browser. Stories are kept in that browser's storage, which holds about 5 MB. Pictures and sound are kept separately in the browser. |
| Windows version | Windows 10 (version 2004) or later. |
| Optional | A manuscript you already have (`.docx`, `.pdf`, `.txt` or `.md`), or a project exported from AI StoryBuilders (`.stybld` or `.stybldmedia`). |

There are no user accounts, sign-in or roles. Everyone who opens the app on a computer or in a browser sees the same stories and settings.

> **Note:** Text that the AI reads is sent to the provider you choose. Blazor DataExchange passes it on to the model's own provider. Ollama keeps everything on the computer that runs it.
>
> When it starts, the browser version asks the AI StoryBuilders website whether an update is available. It sends the app's version and a random ID for that browser, never your stories or your keys.

## How it works

You connect an AI provider once. Then you create a story from a short idea, or import a manuscript, and the AI drafts the characters, locations, timelines and chapters. You refine those story elements and write each chapter section by section, yourself or with the AI. The **Chat** tab answers questions and proposes changes that you approve. The **Knowledgebase** tab holds your own notes, which the AI can read when you ask it to. With a media key, the **Media** tab turns the story into pictures, an audiobook or a video.

```mermaid
flowchart LR
    A[Connect an AI provider] --> B[Create or import a story]
    B --> C[Edit details, timelines, locations and characters]
    C --> D[Write chapters and sections]
    D --> E[Generate a section with AI]
    E --> D
    D --> F[Chat with your story]
    K[Add knowledge base pages] --> E
    K --> F
    D --> M[Make pictures, audiobooks and video]
    D --> X[Export a Word document or project]
```

## Get an API key

An API key lets the app use an AI company's service on your account, and that company charges you directly.
A key works like a password: don't share it, and set a spending limit if the company offers one.
In the app, click **?** beside a key to see the same steps.

### OpenAI key

1. Open the [OpenAI API keys page](https://platform.openai.com/api-keys) and sign in, or create an account.
2. Click **Create new secret key** and leave the permissions on **All**.
3. Copy the key now. It starts with `sk-` and is shown only once.
4. Add credit under **Billing**. A ChatGPT subscription doesn't pay for API use.

For pictures, OpenAI may first ask you to [verify your organization](https://help.openai.com/en/articles/10910291-api-organization-verification).

### Azure OpenAI key

You need an Azure subscription, and three things from it: a key, an endpoint and a deployment name.

1. Open the [Azure portal](https://portal.azure.com/) and create an **Azure OpenAI** resource.
   Microsoft's [step-by-step guide](https://learn.microsoft.com/azure/foundry-classic/openai/how-to/create-resource) shows how.
2. Deploy a model and note its **deployment name**. The app asks for that name, not the model's.
3. In the resource, open **Resource Management**, then **Keys and Endpoint**.
4. Copy **KEY 1** or **KEY 2**, and the **Endpoint**, which looks like `https://<resource>.openai.azure.com/`.

### Anthropic key

1. Open the [Anthropic API keys page](https://platform.claude.com/keys/api-keys) and sign in, or create an account.
2. Click **Create key** and give it a name.
3. For its scope, choose one workspace, not the whole organization.
4. Copy the key now. It is shown only once.
5. Buy credits on the [billing page](https://platform.claude.com/spending/billing). The key doesn't work without them.

### Google AI key

1. Open the [Google AI Studio API keys page](https://aistudio.google.com/apikey), sign in with a Google account and accept the terms.
2. Copy the key that is already there, or click **Create API key**.
3. For pictures and motion clips, [set up billing](https://aistudio.google.com/docs/billing). The free tier doesn't include them.

A new key can take a minute to start working. If an older key is refused, create a new one.

### ElevenLabs key

1. Open the [ElevenLabs API keys page](https://elevenlabs.io/app/developers/api-keys) and sign in, or create an account.
2. Create a key. New keys are restricted, so allow **Text to Speech** and read access to **Voices**.
3. Copy the key now. It is shown only once.

### Blazor DataExchange token

One token works with OpenAI, Anthropic and Google models, paid from prepaid credits.

1. Sign in to Blazor DataExchange and buy credits.
2. In the browser version, click **Use in AIStoryBuilders** there. It sets up everything for you.
3. Otherwise, open the exchange's token list, create a token and copy it. It starts with `dx_`.

If the app doesn't show **Get a token**, ask whoever runs your exchange for its address.

### Ollama setup

Ollama runs AI models on your own computer. It needs no key and costs nothing to use.

1. [Download Ollama](https://ollama.com/download), install it and start it.
2. Download a model that can call tools.
3. In the app, enter Ollama's address. On the same computer it is `http://localhost:11434/`.

For the browser version, also set `OLLAMA_ORIGINS` to the app's address on the computer that runs Ollama.

## 1. Connect an AI provider

Do this first. Until a model is verified, you can't create or write stories. The first time you open the app, it takes you straight to **Settings**.

![Settings on first use, before a provider is connected](images/user-guide/01-settings-first-run.png)

1. Click **Settings** in the top menu.
2. In **AI Provider:**, pick your provider.

   ![The AI Provider list](images/user-guide/02-settings-providers.png)

3. Paste your key in **API Key:**. If you don't have one, click **?** beside **API Key:** for the steps, which are also in [Get an API key](#get-an-api-key). The dark button under the field, for example **An Anthropic API Key is required (Click here to get one)**, goes straight to the provider's website.
4. For **Azure OpenAI**, **Ollama** or **Blazor DataExchange**, enter the endpoint URL.
5. Pick a model from the model list. If the list doesn't load, click **Type a name instead** and type the model or deployment name. The refresh button beside the list reloads it.
6. Optional: click **Test connection** to check the key and model.
7. Click **Save**. The app tests the model before it saves.

**What you should see:** **API Key:** shows **Configured** with **Replace** and **Clear key**, and the model appears under **Verified models** marked **Default** with the date it was verified. On your first visit, the app then takes you to the story library.

![Settings after the key is saved and the model is verified](images/user-guide/04-settings-saved.png)

> **Where your key is kept:** In the browser version, the key is stored unencrypted in this browser and sent only to your provider. Any script or extension with access to the page can read it, so use a key with a spending limit and click **Clear key** on shared computers. In the Windows version, the key is kept in Windows secure storage.

### Manage verified models

Only models under **Verified models** appear in the app's model lists.

- To add another model, pick or type it under **Model to add**, then click **Add model**. The app tests it first.
- To remove a model, click its delete icon and confirm. You can't remove the default model; pick another default first.
- To change the default model, pick it in the model list at the top and click **Save**.

### Connect with Blazor DataExchange

Blazor DataExchange sells prepaid credits that work with OpenAI, Anthropic and Google models through one key. See [how to get a token](#blazor-dataexchange-token).

- **One click (browser version):** sign in to Blazor DataExchange and click **Use in AIStoryBuilders**. AI StoryBuilders opens its **Connect Blazor DataExchange** page, gets a key, tests the recommended model and saves both. You see **Connected.** and your credit balance, then the library.
- **By hand:** in **Settings**, pick **Blazor DataExchange**. Paste an API token (tokens start with `dx_`; **Get a token** opens the exchange's token list), or click **Have a connect code?**, paste a connect code and click **Connect**. A code works once, for about a minute.

In the browser version, the bottom of **Settings** also shows **Browser storage**: how much of the browser's space (about 5 MB) your stories use.

## 2. Create a story

Use this to start a new story from a short idea. The AI drafts the characters, locations, timelines and the first section of each chapter.

1. Click **Home**, then **New Story**.

   ![The empty story library](images/user-guide/05-library-empty.png)

2. Type a **Story Title:** of up to 20 characters.
3. Type a **Short Story Synopsis:** of a few sentences (up to 1,000 characters). In the browser version, you can click the microphone button to dictate it.
4. Pick the number of **Chapters:** (1, 2 or 3).
5. Pick the **AI Model:**.
6. Click **Create Story**.

![The New Story dialog, filled in](images/user-guide/06-new-story-filled.png)

**What you should see:** a progress bar on the library while the AI works, with messages such as **Calling AI provider...** in the corner. This can take a minute or more. When it finishes, the story opens on the **Chapters** tab.

![The library while the story is being created](images/user-guide/07-creating-story.png)

![The new story open on the Chapters tab](images/user-guide/08-workspace-chapters.png)

## 3. Import an existing manuscript

Use this when you already have a draft. The AI splits it into chapters and sections and finds the characters, locations and timelines.

1. Click **Home**, then **Import docx / pdf / txt**.
2. Click **Choose File** and pick a `.docx`, `.pdf`, `.txt` or `.md` file of up to 50 MB.

![The Import docx / pdf / txt dialog](images/user-guide/48-import-manuscript-dialog.png)

**What you should see:** a progress bar with the current step, for example **Chapter 1/2: Generating summary...** or **Chapter 2/2: Identifying characters...**. Long manuscripts take several minutes. When it finishes, the story opens on the **Chapters** tab. The story takes its title from the file name.

![A manuscript import in progress](images/user-guide/49-import-manuscript-progress.png)

![The imported manuscript on the Chapters tab](images/user-guide/50-imported-story.png)

## 4. Open a story and find your way around

Your stories are listed on the **Home** page. Each card shows the title, the story style and when you last edited it.

1. Click a story card, or its **Select** button.
2. Use the tabs to move around: **Details**, **Timelines**, **Locations**, **Characters**, **Chapters**, **Media** (when you have a media key or the story has media), **Knowledgebase** and **Chat**.
3. When you're done, click the **X** at the top right to close the story and return to the library.

![The library with a story](images/user-guide/47-library-with-story.png)

**What you should see:** the story title at the top left and a save indicator at the top right.

- The Windows version saves every change at once and always shows **Saved**.
- The browser version shows **Saving…**, **Unsaved** or **Saved**. If it shows **Save failed**, click **Retry**.

## 5. Set the story details

Use the **Details** tab to set the style and the instructions the AI follows for the whole story.

1. Click the **Details** tab.
2. Pick a **Style:**, such as **Drama**, **Fantasy** or **Mystery**.
3. Edit the **Synopsis:** if you need to (up to 1,000 characters).
4. Click the **+** on **System Message** to open it. This is the writing style sheet the AI follows, such as point of view and tense (up to 1,000 characters).
5. Click the **+** on **World Facts** to open it. Type facts that must always hold in your story (up to 2,000 characters), for example *The island has no radio*.
6. Click **Save**.

![The Details tab with System Message and World Facts open](images/user-guide/09-details.png)

**What you should see:** the message **Story** / **Updated!**. Line breaks in **World Facts** are joined into one paragraph when you save, so end each fact with a full stop.

![The Details tab after saving](images/user-guide/10-details-saved.png)

The **Details** tab also has **Save Word Doc**, **Export Project**, **Export with media** (when the story has media), **Delete** and **Re-load Story**. See [12. Export, back up and maintain a story](#12-export-back-up-and-maintain-a-story).

### Give the story your writing voice

A lexical fingerprint is a short profile of how you write: sentence rhythm, word choice, punctuation, point of view, and the habits you avoid. While a story has one, the AI writes new sections and Story Chat edits in your voice.

1. On the **Details** tab, scroll down to **Writing voice**.
2. Click **Get your lexical fingerprint**. A free, external site opens. Upload a sample of your own prose there (PDF, Word or Markdown, under 5,000 words) and download the `.json` file it gives you.
3. Back in AI StoryBuilders, click **Upload fingerprint** and choose the `.json` file.

**What you should see:** **Fingerprint** / **Saved. New AI writing will use this voice.** The section shows the fingerprint's name, the start of its profile and the upload date.

![The Writing voice section with a fingerprint](images/user-guide/11-writing-voice.png)

- To use a new fingerprint, click **Replace** and choose the new file.
- To stop using it, click **Remove**. Text the AI already wrote is not changed.

While the story has a fingerprint, the AI prompt shows **Writing in the voice of "…" (lexical fingerprint).** and the chat header shows **Voice: …**. The fingerprint is saved with the story, so **Export Project** includes it. If you use Ollama with a small context size, raise the model's context size or remove the fingerprint, because it adds up to about 3,000 tokens to each request.

## 6. Add timelines

Timelines are the periods of your story. Sections, character details and location descriptions can each belong to a timeline, so the AI knows what's true at that point.

1. Click the **Timelines** tab.
2. Click **New Timeline**, or **Edit** on a timeline.
3. Enter the **Timeline Name:** and a **Description:**.
4. Pick a **Start Date:** and, optionally, a **Stop Date:**.
5. Click **Save**.

![The Timelines tab](images/user-guide/12-timelines.png)

![The Edit Timeline dialog](images/user-guide/13-timeline-dialog.png)

**What you should see:** the timeline in the list with its dates.

> **Note:** If you rename a timeline, the app asks you to confirm, then updates the name everywhere in the story. **Delete** removes the timeline from the whole story.

## 7. Add locations

1. Click the **Locations** tab.
2. Click **New Location**, or **Edit** on a location.
3. Enter the **Location Name:**.
4. Click **New Description**. Type the **Location Description:** (up to 100 characters), pick a **Timeline:** if the description is only true at that time, and click **Save**.
5. Click **Save** in the **Edit Location** dialog.

![The Locations tab](images/user-guide/14-locations.png)

![The Edit Location dialog with two descriptions](images/user-guide/15-location-dialog.png)

![The New Location Description dialog](images/user-guide/16-location-description-dialog.png)

**What you should see:** the location in the list, with the timelines of its descriptions, or **No timeline**.

> **Note:** Descriptions aren't saved until you click **Save** in the location dialog. Renaming or deleting a location updates the whole story after you confirm.

## 8. Add characters

1. Click the **Characters** tab.
2. Click **New Character**, or **Edit** on a character.
3. Enter the **Character Name:**.
4. To add a detail, pick a **Background Type:** (**Appearance**, **Goals**, **History**, **Aliases** or **Facts**), then click **Add Background**.
5. Type the **Description:** (up to 100 characters), pick a **Timeline:** if needed, and click **Save**.
6. Click **Save** in the **Edit Character** dialog.

![The Characters tab](images/user-guide/17-characters.png)

![The Edit Character dialog with its details](images/user-guide/18-character-dialog.png)

![The New Character Background dialog](images/user-guide/19-character-background-dialog.png)

**What you should see:** the character in the list, with the start of its first detail.

> **Note:** Details aren't saved until you click **Save** in the character dialog. Renaming a character updates the whole story after you confirm.

## 9. Write chapters and sections

The **Chapters** tab is where you write. Each chapter has a synopsis and is made of sections (paragraphs).

### Work with chapters

1. Click the **Chapters** tab.
2. Pick a chapter in the **Chapters** list on the left.
3. Edit the chapter's **Synopsis** and click **Save**.

To add or remove chapters:

- **New Chapter** adds a chapter at the end. Type its **Synopsis:** (required) and click **Save**.
- The page icon next to **Save** (**Insert chapter before**) adds a chapter before the selected one, after you confirm.
- **Delete** removes the selected chapter after you confirm. It's hidden when the story has only one chapter.

![The New Chapter dialog](images/user-guide/20-new-chapter-dialog.png)

### Write or edit a section

1. Click a section, then click **Edit section**. You can also click the pencil next to it in the outline.
2. Type or edit the text (up to 5,000 characters). In the browser version, the microphone button dictates.
3. Click **Save**.

![The paragraph editor](images/user-guide/21-paragraph-editor.png)

The editor's buttons, from left to right: microphone, **AI** (orange), **Characters**, **Location**, **Timeline**, **Delete section** (red), **Add section above** (green page icon), **Save** with a menu arrow, and **Close editor** (purple).

To add sections:

- **Add section** (below the last section) adds a section at the end. It starts with the same characters, location and timeline as the section before it.
- **Add first paragraph** appears when a chapter is empty.
- **Add section above** in the editor adds a blank section above the one you're editing.

To delete a section, open it, click **Delete section** and confirm.

**What you should see:** the editor closes and the chapter shows your text. If you close the editor with unsaved changes, the app asks **Discard your changes to this section?**

![A chapter with two sections](images/user-guide/28-chapter-two-sections.png)

### Set who and where a section is about

Each section lists its characters, its location and its timeline. The AI uses them when it writes.

1. In the editor, click **Characters**, **Location** or **Timeline**.
2. Check the characters, or pick the location or timeline.
3. Click **Save** to return to the editor, or **Cancel** to keep the old choice.
4. Click **Save** in the editor to keep the change.

![Select Characters](images/user-guide/23-select-characters.png)

### Detect characters and details automatically

1. In the editor, click the arrow next to **Save**.
2. Click **Autodetect Attributes**.
3. The AI reads the section and lists new characters and new details about existing ones. Check the ones you want.
4. Click **Add Characters and Attributes**.

![The Save menu with Autodetect Attributes](images/user-guide/24-save-menu.png)

![The Select Character Attributes dialog](images/user-guide/25-autodetect-attributes.png)

**What you should see:** the section is saved and the editor closes. The details you checked are added to the characters on the **Characters** tab.

## 10. Generate a section with AI

Use this to have the AI write or rewrite a section. It uses the chapter synopsis, the sections before it, and the section's characters, location and timeline.

1. Open a section in the editor, or click **Add section** for a new one.
2. Click the orange **AI** button.
3. Optional: describe what should happen in **Describe paragraph or provide prompt instructions (optional):** (up to 500 characters).
4. Pick the **Number of words to generate:**.
5. Pick the **AI Model:**.
6. Check **Search knowledgebase** if the AI should use your knowledge base pages. It's turned off while the story's knowledge base is empty.
7. Click **Generate**.

![AI Prompt Instructions](images/user-guide/26-ai-prompt.png)

**What you should see:** **Writing...** while the AI works. Then the editor shows the new text with the note **AI rewrote this section. Use Undo to restore the previous text.** The text isn't saved yet.

![The editor after the AI wrote the section](images/user-guide/27-ai-result.png)

1. Read the text and edit it if you like.
2. Click **Save** to keep it, or the **Undo** button (dark, with a curved arrow) to restore the previous text.

## 11. Chat with your story

Use the **Chat** tab to ask questions about your story, check for problems, or ask for changes.

1. Click the **Chat** tab. It's the last tab.
2. Pick a model. This choice is only for this chat.
3. Check **Include Knowledgebase** if the answer may be in your knowledge base pages, or if you want the chat to edit them.
4. Type in **Ask about your story...**, for example *Tell me about the main characters*.
5. Press **Enter** or click **Send**. **Shift+Enter** adds a new line.

![The empty Chat tab](images/user-guide/29-chat-empty.png)

**What you should see:** **Thinking...**, then the answer. Links to knowledge base pages in the answer open that page.

![A chat answer](images/user-guide/30-chat-answer.png)

To start over, click the circular arrow at the top right. The conversation is also cleared when you close the story.

### Apply a change the AI proposes

If you ask for a change, such as *Add a new character named Captain Rourke*, the chat doesn't change the story itself. It shows a **Proposed change** card.

1. Click **Details** on the card to see exactly what will change.
2. Click **Apply** to make the change, or **Discard** to drop it.

![A proposed change with Apply and Discard](images/user-guide/31-chat-proposed-change.png)

**What you should see:** a message that starts with **Applied:** or **Discarded:**. Applied changes show on the other tabs.

![The chat after a change was applied](images/user-guide/32-chat-applied.png)

### Edit knowledge base pages and folders from the chat

With **Include Knowledgebase** checked, the chat can propose to create, rewrite or delete any page, and to create, rename, move or delete folders. For example: *Add to the knowledge base page The Vanished Keeper that he kept the logbook for eleven years*.

Each change is a **Proposed change** card, such as **PROPOSED CHANGE · KB_UPDATE_PAGE**. **Details** shows the page's full new text. Nothing changes until you click **Apply**.

![A proposed knowledge base page edit](images/user-guide/42-chat-kb-update-page.png)

**What you should see:** after **Apply**, the page shows the new text the next time you open the **Knowledgebase** tab. If you saved that page yourself after the chat proposed the edit, **Apply** doesn't overwrite your text; you see **Could not apply the change:**. After a folder rename or move, links to the moved pages are updated.

### Delete pages and folders with Include Knowledgebase off

Deleting works even when **Include Knowledgebase** is unchecked, but the chat can't read your pages then, so give the exact path. For example: *Delete the page The Vanished Keeper.md* or *Delete the folder Drafts*. Check the path on the **PROPOSED CHANGE · KB_DELETE_PAGE** card, then click **Apply** or **Discard**.

![A page delete proposed with Include Knowledgebase unchecked](images/user-guide/43-chat-kb-delete-page.png)

## 12. Export, back up and maintain a story

All of these are on the **Details** tab.

![The Details tab buttons](images/user-guide/44-details-buttons.png)

| Button | What it does |
|---|---|
| **Save Word Doc** | Saves the whole story as a Word document (`.docx`). |
| **Export Project** | Saves the whole story, with its knowledge base and writing voice, as a project file (`.stybld`). Use it as a backup, or to move a story to another computer or browser. |
| **Export with media** | Saves the story with its pictures, recordings and reference sheets as a `.stybldmedia` file. It appears when the story has media. Only version 5.0 and later can open it. |
| **Re-load Story** | Saves every story file again and rebuilds the story graph. It also makes stories from older versions smaller. Use it if chat answers or AI writing seem to miss recent changes. |
| **Delete** | Deletes the story after you confirm. This can't be undone, so export it first. |

**What you should see:**

- **Save Word Doc** and **Export Project**: the browser downloads the file, or the Windows version asks where to save it. Then **The file was saved successfully.**
- **Re-load Story**: **This will save every story file again and rebuild the Knowledge Graph. Continue?** Click **Yes**. A progress window ends with **Re-load complete!**; click **Close**.

  ![Re-load Story finished](images/user-guide/45-reload-story.png)

- **Delete**: **Are you sure?** Click **Yes** to delete and return to the library, or **No** to keep the story.

  ![The Delete Story confirmation](images/user-guide/46-delete-story-confirm.png)

### Import a project file

Use this to restore a backup or open a story exported from another computer.

1. Click **Home**, then **Import Story**.
2. Choose a `.stybld` file (up to 50 MB) or a `.stybldmedia` file (in the browser, up to 250 MB).

**What you should see:** **The project '`<title>`' was successfully imported.** and the story in the library. If a story with the same title exists, the import stops; export and delete the old story first.

> **Browser version:** Each browser keeps its own stories. Clearing the browser's site data deletes them, so export the ones you want to keep.

## 13. Add images, audio and video

You can give each section a picture, give each character a voice, and turn any part of your story into an audiobook or a video. This is optional. It uses your own key from Google AI, OpenAI or ElevenLabs, and that company charges you directly. Both **Google AI** and **OpenAI** make pictures, and Google AI also makes voices and motion clips, so one Google AI key covers all three. Nothing is made until you confirm the numbers.

### Turn it on

1. Click **Settings** and find **Images, voices and video**.
2. Click **Add key** beside a provider, paste the key and save it. You get a key from [Google AI](https://aistudio.google.com/apikey), [OpenAI](https://platform.openai.com/api-keys) or [ElevenLabs](https://elevenlabs.io/app/developers/api-keys); click **?** beside the name for the steps. **Use my AI Settings key** reuses your chat key when it's from the same company.
3. Choose a provider for **Images**, **Voices** and **Motion clips**. In the Windows app you can also choose one for **Lip sync**; it stays off until you do. Each shows the model it uses.

| Provider | Images | Voices | Motion clips | Lip sync (Windows app) |
|---|---|---|---|---|
| Google AI | Yes | Yes | Yes | No |
| OpenAI | Yes | No | No | No |
| ElevenLabs | No | Yes | No | Yes |

![Media keys configured in Settings](images/user-guide/03-settings-media-keys.png)

**What you should see:** the provider shows **Configured** with **Check**, **Replace** and **Clear**. Your stories now have a **Media** tab, and each section on the **Chapters** tab has a place for a picture. Without a key, none of this appears.

> The AI model you chose for writing also writes picture prompts, describes characters and places, and works out who is speaking. Without one, your own text is used as it is.

### Create a picture for a section

Google AI or OpenAI makes the picture, whichever you chose for **Images** in **Settings**. The pictures in this guide were made with Google AI.

1. Open the **Chapters** tab. Choose **Storyboard**, **Cartoon** or **Realistic** above the sections. Pictures in the other styles are kept.
2. Beside a section, type a **Guiding prompt**, or leave it empty and let the AI write one. **Suggest a prompt** (the sparkle button) writes one for you to edit.
3. Click **Create**.
4. Check the numbers in **Create images?** and click **Create**.

![Chapters with picture controls beside each section](images/user-guide/51-chapters-with-media.png)

![The Create images confirmation](images/user-guide/52-create-images-confirm.png)

**What you should see:** a progress bar at the top of the story, such as **Describing characters and places 0 of 4**, with a **Stop** button. Then **Images ready** and the number made. The section shows the picture, its prompt, the label **Image ready** and a **Recreate** button.

![A media job in progress](images/user-guide/53-media-job-progress.png)

![A section with its picture](images/user-guide/54-section-image.png)

To make several pictures at once, tick the sections and use the button that appears, or use the **Media** tab.

| Label | Meaning |
|---|---|
| **Image ready** | The picture is up to date. |
| **Text changed** | You changed the section after the picture was made. Click **Recreate** if it no longer fits. |
| **Declined** | The provider refused the prompt. Edit it and try again. |

### Use the Media tab

The **Media** tab brings everything together.

- **Create**: choose **Images**, **Audiobook** or **Video**, pick what to make it **From** (a chapter, several chapters or the complete story), and click **Review and create**.
- **Reference sheets**: each character, location and timeline has a description and a picture that go along with every picture, so people and places look the same. **Guess missing** has the AI describe the missing ones (marked **Sheet is a guess**). Click a sheet to change its description, pick **Looks different in** for a timeline, or **Recreate image**.
- **Voices**: choose a narrator and a voice for each character, or click **Guess missing**. The play button plays a sample.
- **Finished files**: your audiobooks and videos, with **Play**, **Save** and delete.

![The Media tab](images/user-guide/55-media-tab.png)

![A reference sheet](images/user-guide/62-reference-sheet.png)

![Voices chosen by Guess missing](images/user-guide/56-media-voices.png)

### Create an audiobook

1. On the **Media** tab, choose voices under **Voices**.
2. Choose **Audiobook**, pick a chapter under **From**, and click **Review and create**.
3. Check the number of characters of speech in **Create audiobook?** and click **Create**.

![The Create audiobook confirmation](images/user-guide/57-create-audiobook-confirm.png)

**What you should see:** each chapter becomes one `.m4a` file under **Finished files**, with its length and size.

![A finished audiobook](images/user-guide/58-finished-files.png)

To correct who says a line, click **Who is speaking?** beside the section on the **Chapters** tab. **Play speech** plays a section's recording.

### Create a video

1. On the **Media** tab, choose **Video** and what to make it from.
2. Choose narrated still pictures, or AI motion clips if your **Motion clips** provider is set. Motion clips cost much more. In a clip, the person who is speaking moves their mouth, but the lips only match the exact words when **Lip sync** is on. Lip sync is charged on top of the clips. It works on one person at a time, so a short reply by someone else is matched separately and counts as one more lip sync.
3. Click **Review and create**, check the numbers and click **Create**.

The video is put together on your own computer, so keep the window open until it finishes. If voices are off, the video is silent. **Stop** keeps everything finished so far, and starting again makes only what is missing.

### Create all media at once

**Create all media** makes everything in one go: reference sheets, section pictures, narration, motion clips (when they're on), one audiobook per chapter and a video.

1. Click **Create all media** in a chapter's header on the **Chapters** tab, or **Create all media for story** on the **Media** tab.
2. Choose a **Style**.
3. Under **What to make**, choose **Only missing media** or **Recreate all media**. Recreate all can charge you for everything again.
4. Turn **Make motion clips** off to use still pictures, which costs much less.
5. Check the numbers and click **Create**.

![The Create all media dialog](images/user-guide/63-create-all-media-dialog.png)

### If you delete or rewrite a section

Its picture and recording move to **Unplaced media** on the **Media** tab. Attach them to another section or delete them.

> **Where media is kept:** The Windows version uses the `AIStoryBuildersMedia` folder in your Documents. The browser version keeps media in the browser, so use **Export with media** to back it up.

## 14. Connect an AI agent

An AI agent, such as a coding assistant or an assistant in your browser, can use AI StoryBuilders for you. It can read and change your stories, write with AI and create media. Both versions have this, and it is off until you turn it on.

| | Windows version | Browser version |
|---|---|---|
| Works with | Agents on this computer that support MCP | Agents in the same browser that support WebMCP |
| To set up | Turn it on, then paste an address into the agent | Turn it on. Your browser must support WebMCP. |
| Works while | The AI StoryBuilders window is open | The AI StoryBuilders tab is open |

### Windows version

1. Open **Settings** and scroll to **AI agents on this computer**.
2. Turn on **Let AI agents on this computer use AI StoryBuilders**. It starts at once.
3. When it says **Ready**, click **Copy client settings** and paste them into your agent's MCP settings.
4. Click **Check from this app** to make sure it works.
5. Keep the window open while the agent works.

![Windows app: the AI agents panel](images/user-guide/65-settings-mcp-server-windows.png)

### Browser version

1. Open **Settings** and scroll to **AI agents in this browser**.
2. Turn on **Let AI agents in this browser use AI StoryBuilders**. It starts at once.
3. When it says **Ready**, click **Check from this page** to make sure it works.
4. Click **Copy prompt** and paste it into your browser agent's chat. There are no settings to paste: the agent finds the tools on the page, and the prompt tells it where to start.
5. Keep the tab open while the agent works.

![Browser app: the AI agents panel](images/user-guide/66-settings-webmcp-browser.png)

WebMCP is new, and most browsers don't have it turned on yet. If yours doesn't, the panel says so and the rest of the app works as usual:

![Browser app: the message in a browser without WebMCP](images/user-guide/67-webmcp-unsupported.png)

In a recent version of Chrome or Microsoft Edge you can try it:

1. Close every window of that browser. If it keeps running in the background (its icon stays near the clock), right-click that icon and choose **Exit** (Chrome) or **Close Microsoft Edge** (Edge). The browser ignores the next step if it's already running.
2. Start the browser with WebMCP turned on. Open **Command Prompt** (not PowerShell) and run the line for your browser:

   | Browser | Command |
   |---|---|
   | Chrome | `start chrome --enable-features=WebMCPTesting,WebMCP` |
   | Edge | `start msedge --enable-features=WebMCPTesting,WebMCP` |

   Typing just `chrome.exe` or `msedge.exe` there doesn't work, because Command Prompt doesn't look in the browser's folder; `start` does. The browser needs both names. The flag `chrome://flags/#enable-webmcp-testing` turns on only the first, which isn't enough by itself.
3. Open the app, go to **Settings** and scroll to **AI agents in this browser**. The message is gone, and the switch connects.

If the message is still there, the browser was still running and ignored the command. To check, open `chrome://version` in Chrome or `edge://version` in Edge: the **Command line** row must include `--enable-features=WebMCPTesting,WebMCP`. If it doesn't, the browser is probably set to keep running after you close its windows:

- **Chrome:** turn off **Settings** > **System** > **Continue running background apps when Google Chrome is closed**.
- **Edge:** in **Settings** > **System and performance**, turn off **Startup boost** and **Continue running background extensions and apps when Microsoft Edge is closed**.

Or end every **chrome.exe** or **msedge.exe** in Task Manager. Then repeat steps 1 to 3.

This is a test feature that applies to every site while the browser runs this way. To turn it off, close the browser and start it as usual. You also need an agent that can use WebMCP. An agent outside the browser can't reach the tab; use the Windows version for that.

### Choose what agents may do

These options are the same in both versions, and each change is saved at once.

- **What agents may do:** untick a group, such as **Delete** or **Media**, and agents can't see or use those tools.
- **Ask me before anything that deletes:** the app shows what the agent wants to delete and waits for you. Click **Delete** to go ahead, or **Don't allow**. If you don't answer in 2 minutes, nothing happens.
- **Spending:** by default the app also asks before anything that costs money. Click **Allow** to go ahead, or **Don't allow**. If you don't answer in 2 minutes, nothing happens.
- **Let agents spend money without asking me:** turn this on if you'd rather confirm in your agent's chat. The app asks you once to be sure. After that, the agent is told to show you each estimate and go ahead only if you agree, and the app shows a short notice, "An AI agent is spending", for each paid call. Click the notice to make the app ask you again.

![The app asks before an agent spends money](images/user-guide/68-agent-confirm-paid.png)

When an agent changes the story you have open, the page shows the change by itself:

![A section an agent just changed](images/user-guide/69-agent-edit-refreshes.png)

Good to know:

- **Windows version:** any program on this computer can reach it, and there is no password. Turn it off when you don't use it.
- **Browser version:** any agent your browser lets use this page can reach it, including one in a browser extension.
- Anything that costs money returns an estimate first. The agent has to call again with that estimate to go ahead.
- Agents never see your API keys.
- A story an agent deletes is exported first: to the `AIStoryBuildersExports` folder in your Documents (Windows), or to your browser's downloads.
- **Windows version:** to let an agent import a file, put it in the `AIStoryBuildersImports` folder in your Documents. Agents can't open files anywhere else, except stories they exported. The app makes the folder the first time an agent imports something; you can also make it yourself.
- **Windows version:** to let an agent import a file, put it in the `AIStoryBuildersImports` folder in your Documents. Agents can't import from anywhere else, except files they exported. The app makes the folder the first time an agent tries to import something; you can also make it yourself.
- In the browser version an agent can't open files on your computer. When it wants to import one, the app asks you to choose the file.

## 15. Build a knowledge base

Each story can have a knowledge base: your own Markdown notes, such as world history, rules or research. Pages are separate from the characters, locations and timelines. Link pages with `[[Page name]]`. The AI reads them when you check **Search knowledgebase** in the AI prompt or **Include Knowledgebase** in the chat.

### Create a page

1. Click the **Knowledgebase** tab.
2. Click **Create first page**, or the new page icon at the top of **EXPLORER**.
3. Type the **Page name** (up to 120 characters; it's saved as a `.md` file) and click **Create**.

![The empty knowledge base](images/user-guide/33-kb-empty.png)

![The New page dialog](images/user-guide/34-kb-new-page-dialog.png)

A name can't contain `/` or `\`. To put a page in a folder, create the folder first, then use **New page here**.

![The New page dialog refusing a name with a slash](images/user-guide/61-kb-name-error.png)

### Write a page

1. Write in **Design** (formatted), **Source** (plain Markdown) or **Preview** (read-only).
2. To link to another page, type its name in double brackets, for example `[[The Vanished Keeper]]`.
3. Click **Save**, or press **Ctrl+S**. **Revert** throws away unsaved edits.

![A new page in Design view](images/user-guide/35-kb-page-design.png)

![A page in Source view](images/user-guide/36-kb-page-source.png)

**What you should see:** in **Preview**, links to pages that don't exist yet have a broken-link icon and a dashed underline.

![A page in Preview with unresolved links](images/user-guide/37-kb-page-preview.png)

The **Links** panel lists the page's **Outgoing** links, its **Backlinks** and **Unresolved** links. Click **Create** next to an unresolved link to make that page. **Show in graph** opens the graph.

![The Links panel with a backlink](images/user-guide/38-kb-links-panel.png)

### Organize pages

- Click the new folder icon at the top of **EXPLORER** to add a folder.
- Type in **Search pages** to find a page.
- Right-click a page or folder for **Open**, **New page here**, **New folder here**, **Rename (F2)**, **Move to…** and **Delete (Del)**. You can also drag pages into folders.
- When you rename or move a page, links to it in other pages are updated.

![The page menu](images/user-guide/41-kb-context-menu.png)

> **Deleting pages:** In the Windows version, deleted pages go to the Recycle Bin. In the browser version, they're deleted permanently.

### Explore the graph

1. Click **Graph** at the top of the **Knowledgebase** tab.
2. Choose **Whole graph**, or **Around page** to see only the pages near the open page.
3. Turn **Missing pages** on or off. Missing pages are links to pages that don't exist yet, shown with a dashed outline.
4. Type in **Find a node** to find a page.
5. Click a page to see its links and text. Click **Open** to edit it, or **Show around** to center the graph on it.

Scroll to zoom, drag to pan, and drag a page to move it.

![The knowledge graph](images/user-guide/39-kb-graph.png)

![The knowledge graph with a page selected](images/user-guide/40-kb-graph-node.png)

## 16. Check the log and get help

The log records what the app did and any errors. Check it when something doesn't work.

1. Click **Logs** in the top menu.
2. Read the **Date** and **Entry** columns. The newest entries are first.
3. Click **Export Log** to save the log, for example to send to support.
4. Click **Clear Log**, then **Yes**, to empty it.

![The Logs page](images/user-guide/59-logs.png)

> The log can contain parts of your story and of the AI's answers. Read it before you share it.

Click **Help** in the top menu to read this guide inside the app. The **CONTENTS** list on the left jumps to each section.

![The Help page](images/user-guide/64-help.png)

## Troubleshooting

Most problems show a message in the top-right corner, like this one:

![An error message for a missing story title](images/user-guide/60-error-title-required.png)

| Symptom | Cause | Fix |
|---|---|---|
| The app opens on **Settings**, or the library says "Connect an AI provider and verify a model before you create or write stories." | No provider is set up, or no model is verified. | Follow [1. Connect an AI provider](#1-connect-an-ai-provider). |
| A model list says "No verified models. Verify a model in Settings." | There's no verified model. | Save a model in **Settings** so it's verified. |
| "Invalid API Key - must start with: sk-" | The OpenAI key is incomplete or isn't an OpenAI key. | Copy the full key again, or [get a new one](#openai-key). |
| "Enter the API key for this provider and endpoint. A saved key is only sent where it was saved for." | You changed the provider or the endpoint address. | Paste the key for the new address and click **Save**. |
| "Enter an API key.", "Enter the endpoint URL." or "Pick or type a model name." | A required field is empty. | Fill in the field and click **Save**. |
| "Enter a full URL that starts with https:// or http://." | The endpoint isn't a full web address. | Enter it like `https://<resource>.openai.azure.com/`. |
| "`<model>` did not pass the `<stage>` check: `<message>` Nothing was saved." | The model couldn't connect, call a tool, or read a small story graph correctly. | Check the key and endpoint. If the stage is the tool call or knowledge graph check, pick a larger, newer model. |
| "The provider rejected the API key (`<code>`). Check the key in Settings." | The key is wrong, expired or out of credit. | Click **Replace** and paste a valid key. [Get an API key](#get-an-api-key) shows where to find one and which companies need credit first. |
| "The browser blocked the request to `<host>`, or it couldn't be reached." | Browser version only. The provider doesn't accept requests from this page, or it's down. | For Ollama, set `OLLAMA_ORIGINS` to the app's address. For Azure OpenAI, allow the app's address in the resource's CORS settings. |
| "This connect link has expired or was already used. …" | A Blazor DataExchange connect code works once, for about a minute. | Click **Use in AIStoryBuilders** on the exchange again, or copy a new code. |
| "Your Blazor DataExchange account has too many API tokens. …" | The exchange limits tokens per account. | Revoke a token you don't use, then connect again. |
| "The browser couldn't reach Blazor DataExchange at `<host>`. …" | The exchange is down, or doesn't accept requests from this page. | Try again later. |
| "Model '`<model>`' has not passed the capability check. Verify it in Settings." | The model was removed from **Verified models**, or you changed provider. | Add the model again, or pick another one. |
| "Add an API key in Settings" | The key was cleared. | Enter a key in **Settings** and click **Save**. See [Get an API key](#get-an-api-key). |
| "AI provider authentication failed: `<message>`" | The provider refused the key during an AI task. | Check or replace the key in **Settings**. See [Get an API key](#get-an-api-key). |
| "Story Title is required" | The title is empty. | Type a title. |
| "Story Title cannot contain / \ : * ? " < > \| or #", "Story Title cannot contain '..'." or "Story Title cannot start or end with a space or a dot." | The title has characters that can't be used in a file name. | Remove them. |
| "'`<title>`' is a reserved name. Choose another title." | Windows reserves that name, for example `CON` or `NUL`. | Pick another title. |
| "Story name already exists" | Another story has the same title, ignoring capitals. | Pick another title, or delete the old story. |
| "The story `<title>` already exists. Backup and delete it before trying to import a new version." | The project's story is already in the library. | Export the existing story, delete it, then import again. |
| "The version of the file you are trying to import is not compatible with this version of AI Story Builders. …" | The project file is from a newer version, or isn't a valid project. | Update AI StoryBuilders, or export the project again. |
| "The file is larger than 50 MB." or "The file is too large to import." | The file is over the import limit. | Split the manuscript, or remove images from it. |
| "Unsupported file format: `<extension>`" | The manuscript isn't a `.docx`, `.pdf`, `.txt` or `.md` file. | Save it in one of those formats. |
| "A story named '`<title>`' already exists. Rename the file, or delete that story first." | The manuscript's file name matches a story. | Rename the file, or delete that story. |
| "Timeline Name is required", "Location Name is required" or "Character Name is required" | The name is empty. | Type a name. |
| "Timeline Name already exists. Choose a new name" (or the same for locations and characters) | Another item has that name. | Pick a different name. |
| "Start Date is required" or "Start Date must be before Stop Date" | The timeline dates are missing or in the wrong order. | Set a start date before the stop date. |
| "Description is required" | A location description or character detail is empty. | Type a description. |
| A location description or character detail stops at 100 characters. | These fields hold up to 100 characters. | Shorten the text, or add a second detail. |
| "Synopsis is required" | A new chapter needs a synopsis. | Type a short synopsis. |
| "Paragraph content is required" | You saved an empty section. | Type some text, or use **Delete section**. |
| **Search knowledgebase** or **Include Knowledgebase** is greyed out: "This story's knowledge base is empty" | The story has no knowledge base pages. | Add a page on the **Knowledgebase** tab. |
| "The knowledge base search timed out. The paragraph was written without it." | The search took too long. | Generate again if you need the notes used. |
| A chat answer shows "Error: `<message>`" and **Retry**. | The provider returned an error. | Click **Retry**. If it keeps failing, check **Settings** and **Logs**. |
| "This change is no longer pending." | That proposal was already applied or discarded. | Ask the chat again. |
| "Names can't contain '/' or '\'." or "'`<name>`' already exists in this folder." | A knowledge base page or folder name isn't allowed. Put pages in folders with **New folder** instead of a slash. | Pick another name. |
| "Page too large" | A knowledge base page is over 1 MB. | Split it into smaller pages. |
| **This page changed** | The page was changed somewhere else while you edited it. | Click **Reload** to get the latest version, or **Overwrite** to keep your text. |
| "This file does not match a lexical fingerprint. …", "The fingerprint file is not valid JSON." or "The file is larger than 1 MB." | The **Writing voice** file isn't a fingerprint, is damaged or is too big. | Upload the `.json` file the fingerprint site gave you, without editing it. |
| **Writing voice** says "This story's fingerprint file can't be read, so the AI isn't using it." | The story's fingerprint file is damaged, for example in a project from someone else. | Click **Replace** or **Remove**. |
| "The provider declined this image. Edit the prompt and try again." | The image provider refused the prompt. | Change the **Guiding prompt** and click **Create** again. |
| "The provider is limiting requests. Wait a little, then run it again." | Too many requests in a short time. | Wait, then create again. Only what's missing is made. |
| "The provider took too long. It may still have charged you." | A media request timed out. | Check your provider's usage before trying again. |
| "Something is already being created. Wait for it to finish, or stop it first." | One media job runs at a time. | Wait for it, or click **Stop**. |
| "Images are off. Turn them on in Settings." or "Speech is off. Turn it on in Settings." | No provider is chosen for **Images** or **Voices**. | Choose one under **Images, voices and video** in **Settings**. |
| "This device can't encode video. Try a current version of Chrome or Edge, or the Windows app." | The browser can't build video files. | Use a current Chrome or Edge, or the Windows version. |
| "Storage is full. Everything finished so far is kept." | The browser or disk has no room for more media. | Delete unused media on the **Media** tab, or free space. |
| "Browser storage is full. Your latest changes are kept in this tab but are not saved." | Browser version only. The space for stories (about 5 MB) is used up. | Click **Export Project**, delete stories you don't need, then click **Retry**. |
| "Browser storage is almost full. …" | Browser version only. Storage is 80% full or more. | Export and delete stories you don't need. |
| The save indicator shows **Save failed**. | Browser version only. The last save didn't finish. | Click **Retry**. |
| A story card shows "Story data is missing from browser storage". | Browser version only. The story's data was removed, for example when site data was cleared. | Remove it from the library, then use **Import Story** with your latest backup. |
| "This story was changed in another tab" | Browser version only. The same story is open in two tabs. | Click **Reload** or **Keep mine**. Use one tab at a time. |
| "This story doesn't exist." | The link points to a story that was deleted or renamed. | Go back to the library. |
| "The port must be between `<min>` and `<max>`." | Windows version only. The MCP server port is out of range. | Enter a port in that range. |
| "This browser doesn't support WebMCP yet." | Browser version only. AI agents can't use the app in this browser. | See [Connect an AI agent](#14-connect-an-ai-agent). |
| "Couldn't start: Port `<port>` is in use." | Windows version only. Another program, or a second AI StoryBuilders window, uses the port. | Close it, or change **Port** in the AI agents panel. |

## Frequently asked questions

**Can I use AI StoryBuilders V1 and this version together?**
Yes. The Windows version reads and writes the same story files as V1, in `Documents\AIStoryBuilders`. Run only one at a time. If both edit the same story at once, the last save wins.

Don't use **Re-load Story** in V1. It cuts every section that has more than one line down to its first line. **Re-load Story** in this version is safe.

**Where are my stories stored?**
In the Windows version, in `Documents\AIStoryBuilders`, one folder per story, with media in `Documents\AIStoryBuildersMedia`. In the browser version, in that browser's storage on your computer. Use **Export Project** or **Export with media** to back up either one.

**Is my story sent to the cloud?**
Only the text the AI needs for a task is sent, and only to the provider you chose in **Settings**. The app picks the related scenes to send on your computer. With Ollama, nothing leaves the computer that runs it.

**Can the chat change my story without asking?**
No. The chat only proposes changes. Nothing changes until you click **Apply**.

**Why isn't my model in the list?**
Only verified models are listed. Add the model under **Verified models** in **Settings**. If it fails the test, it can't reliably do the app's AI tasks.

**How much do pictures, voices and video cost?**
Your provider charges you directly at its own prices. Before anything is made, the app shows how many pictures, how many characters of speech how many motion clips and how many lip syncs it will ask for. Motion clips cost much more than still pictures. Their number depends on how long the speech is. If the recorded speech needs more seconds of clips than you agreed to, the app stops before making any and asks you again.

**Is my writing sample or fingerprint sent anywhere?**
AI StoryBuilders never contacts the fingerprint site; it only links to it. The fingerprint is stored with the story and sent only to your AI provider, inside the prompts that already contain your story.

**Why is there no microphone button?**
Dictation is only in the browser version.

**How do I move a story to another computer or browser?**
Click **Export Project** (or **Export with media**) on the **Details** tab. On the other computer or browser, click **Import Story** on the **Home** page and choose the file.
