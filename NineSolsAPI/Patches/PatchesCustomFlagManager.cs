using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using HarmonyLib;
using System.Reflection.Emit;

namespace NineSolsAPI.Patches;

[HarmonyPatch]
[SuppressMessage("ReSharper", "InconsistentNaming")]
internal class PatchesCustomFlagManager {
    internal static void PatchNewSaveFormat(Harmony harmony) {
        harmony.PatchAll(typeof(PatchesCustomFlagManager));
        harmony.PatchAll(typeof(NewSaveFormat));
        harmony.PatchAll(typeof(NewSaveFormat.ReadMetaInSave_TargetMethod));
        harmony.PatchAll(typeof(LoadFile_TargetMethod));
    }
    internal static void PatchOldSaveFormat(Harmony harmony) {
        harmony.PatchAll(typeof(PatchesCustomFlagManager));
        LoadFile_TargetMethod.newSaveFormat = false;
        harmony.PatchAll(typeof(OldSaveFormat.SaveCurrentMeta_TargetMethod));
        harmony.PatchAll(typeof(LoadFile_TargetMethod));
    }

    [HarmonyPatch(typeof(SaveSlotUIButton), nameof(SaveSlotUIButton.Submit))]
    [HarmonyPrefix]
    private static bool Submit(SaveSlotUIButton __instance) {
        return CustomFlagManager.CheckModDesyncsBeforeLoadSave(__instance);
    }

    [HarmonyPatch(typeof(StartMenuLogic), nameof(StartMenuLogic.CreateOrLoadSaveSlotAndPlay))]
    [HarmonyPrefix]
    private static void CreateOrLoadSaveSlotAndPlay(int slotIndex, bool SaveExists) {
        if (SaveExists)
            CustomFlagManager.InsertCustomFlags(slotIndex);
    }

    [HarmonyPatch(typeof(StartMenuLogic), "NewGameChangeScene")]
    [HarmonyPrefix]
    private static void NewGameChangeScene(int slotIndex) {
        CustomFlagManager.InsertCustomFlags(slotIndex);
    }

    [HarmonyPatch(typeof(SaveManager), nameof(SaveManager.DeleteSave))]
    [HarmonyPrefix]
    private static void DeleteSave(int i) {
        CustomFlagManager.DeleteSlot(i);
    }

    public class LoadFile_TargetMethod {
        internal static bool newSaveFormat = true;

        private static Type accessClass = typeof(SaveManager);
        private static Type accessStructGeneric = null!;
        private static Type accessStruct = null!;
        private static MethodInfo accessMethod = null!;
        private static FieldInfo accessField = null!;

        private static string loadFileStateMachineName = "<LoadFile>d__59`1"; // Old name

        [HarmonyTargetMethod]
        private static MethodBase TargetMethod() {
            if (newSaveFormat) {
                loadFileStateMachineName = "<LoadFile>d__5`1"; // New name
                accessClass = AccessTools.Inner(typeof(SaveManager), "DeprecatedApi"); // Old save formats can still be read in newer game versions, but the reading logic got moved somewhere else.
            }

            accessStructGeneric = AccessTools.Inner(accessClass, loadFileStateMachineName);
            accessStruct = accessStructGeneric.MakeGenericType(typeof(SaveSlotMetaData));
            accessMethod = AccessTools.Method(accessStruct, "MoveNext");
            accessField = accessStruct.GetField("relativePath");

            return accessMethod;
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions) {
            var code = new List<CodeInstruction>(instructions);

            int insertionIndex = -1;
            for (int i = 0; i < code.Count - 1; i++) {
                if (
                    code[i].opcode == OpCodes.Call &&
                    code[i + 1].opcode == OpCodes.Call
                ) {
                    insertionIndex = i + 1;
                    break;
                }
            }

            if (insertionIndex == -1) {
                NineSolsAPICore.Instance.titlescreenModifications.modList.transpilerFailed = true;
                Log.Error($"{loadFileStateMachineName} MoveNext transpiler failed!");
                foreach (var instruction in instructions)
                    Log.Error($"{instruction.opcode} {instruction.operand}");

                return instructions;
            }

            var readMetaInstructions = new List<CodeInstruction>() {
                new CodeInstruction(OpCodes.Dup),
                new CodeInstruction(OpCodes.Ldarg_0),
                new CodeInstruction(OpCodes.Ldfld, accessField),
                new CodeInstruction(CodeInstruction.Call(() => CustomFlagManager.ReadModListBeforeJSONDeserialization(default, default)))
            };
            code.InsertRange(insertionIndex, readMetaInstructions);

            return code;
        }
    }
    
    public class NewSaveFormat { // Save format used after 2024/07/18 patch
        [HarmonyPatch(typeof(GameFlagManager), "FlagsToBinary")]
        [HarmonyTranspiler]
        private static IEnumerable<CodeInstruction> FlagsToBinary_Transpiler(IEnumerable<CodeInstruction> instructions) {
            var code = new List<CodeInstruction>(instructions);
            int insertionIndex = -1;
            for (int i = (code.Count - 1); i > 0; i--) {
                if (
                    code[i - 1].opcode == OpCodes.Callvirt &&
                    code[i].opcode == OpCodes.Call &&
                    code[i + 1].opcode == OpCodes.Stfld
                ) {
                    insertionIndex = i + 1;
                    break;
                }
            }

            if (insertionIndex == -1) {
                NineSolsAPICore.Instance.titlescreenModifications.modList.transpilerFailed = true;
                Log.Error("GameFlagManager FlagsToBinary transpiler failed!");
                foreach (var instruction in instructions)
                    Log.Error($"{instruction.opcode} {instruction.operand}");

                return instructions;
            }

            code.Insert(insertionIndex, CodeInstruction.Call(() => CustomFlagManager.InsertModListBeforeBinarySerialization(default)));
            return code;
        }

        public class ReadMetaInSave_TargetMethod {
            /*
            Because ReadMetaInSave() is an async method, the compiler turns it into a state machine. The CIL instructions that are needed to transpile requires HarmonyTargetMethod.
            HarmonyTargetMethod needs to be in its own class as it would otherwise affect the other patches.
            Even without changing anything, transpiler breaks for no reason unless I replace a specific instruction that I hope wasn't important for something else.
            */
            private static Type accessStruct = AccessTools.Inner(typeof(SaveManager), "<ReadMetaInSave>d__109");
            private static MethodInfo accessMethod = AccessTools.Method(accessStruct, "MoveNext");
            private static FieldInfo accessField = accessStruct.GetField("saveDirectory");

            [HarmonyTargetMethod]
            private static MethodBase TargetMethod() {
                return accessMethod;
            }

            private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions) {
                var code = new List<CodeInstruction>(instructions);

                int overwriteFixInsertionIndex = -1;
                for (int i = 1; i < code.Count; i++) {
                    if (code[i].opcode == OpCodes.Newobj) {
                        overwriteFixInsertionIndex = i + 1;
                        break;
                    }
                }
                int readMetaInsertionIndex = -1;
                for (int i = 1; i < code.Count; i++) {
                    if (
                        code[i - 1].opcode == OpCodes.Call &&
                        code[i].opcode == OpCodes.Call
                    ) {
                        readMetaInsertionIndex = i + 1;
                        break;
                    }
                }

                if (overwriteFixInsertionIndex == -1 || readMetaInsertionIndex == -1) {
                    NineSolsAPICore.Instance.titlescreenModifications.modList.transpilerFailed = true;
                    Log.Error("<ReadMetaInSave>d__109 MoveNext transpiler failed!");
                    foreach (var instruction in instructions)
                        Log.Error($"{instruction.opcode} {instruction.operand}");

                    return null!; // As stated above, patching with the instructions unchanged somehow breaks it. Returning a null seems to have Harmony cancel the patch and leave the instructions alone.
                }

                code[overwriteFixInsertionIndex].opcode = OpCodes.Pop; // The "fix."

                var readMetaInstructions = new List<CodeInstruction>() {
                new CodeInstruction(OpCodes.Dup),
                new CodeInstruction(OpCodes.Ldarg_0),
                new CodeInstruction(OpCodes.Ldfld, accessField),
                new CodeInstruction(CodeInstruction.Call(() => CustomFlagManager.ReadModListBeforeJSONDeserialization(default, default)))
            };
                code.InsertRange(readMetaInsertionIndex, readMetaInstructions);

                return code;
            }
        }
    }

    public class OldSaveFormat {
        public class SaveCurrentMeta_TargetMethod {
            private static Type accessStruct = AccessTools.Inner(typeof(SaveManager), "<SaveCurrentMeta>d__86");
            private static MethodInfo accessMethod = AccessTools.Method(accessStruct, "MoveNext");

            [HarmonyTargetMethod]
            private static MethodBase TargetMethod() {
                return accessMethod;
            }

            private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions) {
                var code = new List<CodeInstruction>(instructions);

                int insertionIndex = -1;
                for (int i = code.Count - 1; i > 0; i--) {
                    if (
                        code[i - 1].opcode == OpCodes.Ldloc_2 &&
                        code[i].opcode == OpCodes.Call
                    ) {
                        insertionIndex = i + 1;
                        break;
                    }
                }

                if (insertionIndex == -1) {
                    NineSolsAPICore.Instance.titlescreenModifications.modList.transpilerFailed = true;
                    Log.Error("<SaveCurrentMeta>d__86 MoveNext transpiler failed!");
                    foreach (var instruction in instructions)
                        Log.Error($"{instruction.opcode} {instruction.operand}");

                    return instructions;
                }

                code.Insert(insertionIndex, CodeInstruction.Call(() => CustomFlagManager.InsertModListBeforeBinarySerialization(default)));

                return code;
            }
        }
    }
}