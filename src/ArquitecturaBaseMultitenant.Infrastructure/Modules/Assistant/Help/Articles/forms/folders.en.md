# Form and catalog folders

Folders organize the organization's forms and catalogs into up to **two levels** (top-level folders and subfolders), up to **500 folders per organization**. Folders only organize items: they never grant or revoke permissions, nor change the company scope of any form or catalog.

## What goes into folders and how it appears

- A form or catalog can belong to **multiple folders** at the same time.
- Each folder has a unique name within its level or parent folder and a **single Unicode emoji** (default `📁`), valid on both top-level folders and subfolders.
- The **sidebar folder menu** only shows **active published forms** that the person can open with their effective permission: response sheet when reading responses, approvals when deciding pending tasks, entry when only submitting, or design when only managing. Drafts and catalogs never appear in the forms navigation menu.
- In the **Forms** and **Catalogs** listings, you can filter by folder (selecting a top-level folder includes its subfolders) or by **Without folder**, and assign folders using **Folders…** from a row or editor.

## Permissions and safe operations

- Members who manage forms (`forms.manage`) can create folders, edit their name or emoji, move them between top level and subfolders, delete folders, and assign forms.
- Members who manage catalogs (`formcatalogs.manage`) can see all existing folder destinations in the organization to assign their catalogs, without seeing forms or creating folders.
- **Safe deletion:** deleting a folder (including a top-level folder with subfolders) removes the folder, its subfolders, and links after showing the affected counts, while **preserving all forms, responses, and catalogs intact**.
- **System folders** (created for library standards) cannot be moved or deleted, though their name and emoji can be edited.

## How to suggest and organize with the assistant or MCP

- To find the folder where a form is opened, look it up with `search` in `org_form_folder_menu`.
- To find unorganized items, list forms and catalogs with `withoutFolder: true` and compare them against existing folders (`org_form_folders`).
- Suggest a clean 1- or 2-level structure (by department, workflow, or process) with short names and a matching emoji.
- If several folders share a name, point to the right one by its identifier or as `Folder / Subfolder`.
- When moving, always give the destination: empty means top level. Before deleting, check the counts in `org_form_folder`.
- Over MCP, to assign folders to a form or a catalog, send as `version` the `foldersVersion` from its row in `org_forms` or `org_form_catalogs`. Each assignment returns the `version` to use for the next one.
- Folders cannot be looked up or changed over WhatsApp yet: use the app.
- Create or edit folders and assign forms or catalogs using the folder actions while always respecting the caller's effective permissions.
