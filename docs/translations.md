# Formation Manager translations

Formation Manager v0.7.0 exposes its Party, Order of Battle, profile dialog, and Mod Options text through Bannerlord's localization system. Players can install a translation as a separate module alongside Formation Manager. English is included with the main module and each keyed string also has inline English as a fallback.

## Create a standalone language pack

1. Copy [the module template](translation-pack) into the game's `Modules` folder and name the copy `FormationManager.French`, or choose a unique module ID for your language and variant. Set the display name and ID in the copy's `SubModule.xml`. Keep the dependency on `FormationManager`.
2. The template uses French. For another language, use the folder code and `LanguageData` attributes from the matching language entry in `Modules/Native/ModuleData/Languages`. Keep the pack's single `LanguageFile` entry and update its `xml_path` to point to your strings file.
3. Copy [the English strings](../FormationManager/ModuleData/Languages/formation_manager_strings.xml) beside the pack's `language_data.xml`. Change the file's `tag language` to the same language ID and translate the `text` attributes. Keep the string IDs and tokens such as `{NAME}` and `{COUNT}`. You can move tokens within a sentence. Save in UTF-8 and escape XML characters such as `&amp;` for an ampersand.
4. Enable Formation Manager and the pack in the launcher. Select the target language in Bannerlord's gameplay options and restart. Check Mod Options, Party, and Order of Battle, including long labels and summaries with profile names and counts. Missing entries use the English fallback.
5. Zip the pack folder with its `SubModule.xml` and `ModuleData`. List Formation Manager v0.7.0 or later as a requirement and link to the main mod. For multiple variants in the same language, use distinct module IDs and ask players to enable one at a time.

Send the translated module folder or submit a pull request if you'd like the pack to be shared with the project.
