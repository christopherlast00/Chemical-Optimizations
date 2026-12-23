using System;
using System.Collections.Generic;
using System.ComponentModel;
using HarmonyLib;
using LiquidLibrary;

namespace ChemicalOptimizations
{
    [HarmonyPatch(typeof(MachineHeatingPlate), nameof(MachineHeatingPlate.HeatingPlate))]
    public class HeatingPlateOptimization
    {
        // When there is no container, this is ~30-40x faster than vanilla. otherwise, it is faster by ~2x
        public static void OneSecondHeatingPlate(GameItem machine, GameSlotInventory container_slot, PixelWindow window, MachineryText temp_label)
        {
            // If there is no container, immediately skip to save as much time as possible
            GameItem item = container_slot.childItem;
            if (item == null) {
                temp_label.SetText(LocHelper.GetLocalizedMechanic("mech_heating_plate_temp_na"));
                return;
            }

            
            int target_temperature = machine.ReadTagInt("CURRENT_TARGET_TEMP");
            // Create a variable for temperature beforehand so we can reuse it later
            double? container_temp = null;
            // Update temperature text only if the window for the machine is open
            if (!ChemicalHelper.IsNightSimulationRunning)
            {
                if (window.IsVisible())
                {
                    container_temp = item.ReadTagDouble("CONTAINER_TEMP_TAG");
                    temp_label.SetText(MetaHelper.FormatTemperature((int) container_temp));
                }
            }

            // Stop if the heating plate is off
            int state = machine.ReadTagInt("HEATING_PLATE_STATE");
            if (state == 0) return;
            
            if (ModLiquidLibrary.IsEmpty(item)) return;

            double temp = container_temp == null ? item.ReadTagDouble("CONTAINER_TEMP_TAG") : (double) container_temp;
            if (temp > target_temperature) return;

            int upgrade_count = machine.ReadTagInt("CHEMICAL_MACHINE_UPGRADE_COUNT");

            double heating_factor = state == 2 ? 30 : 10;
            if (upgrade_count == 3) heating_factor *= 4;
            else if (upgrade_count == 4) heating_factor *= 16;

            double max_diff = (target_temperature - temp) * (heating_factor / 350) + 1;
            double final_temp = Math.Min(temp + max_diff, target_temperature);

            if (final_temp != temp)
            {
                item.ModifyTag("CONTAINER_TEMP_TAG", (tag) => tag.SetDouble(final_temp));
                item.EnableTag("HEATING_TAG");
            }
        }

        public static void ModulesChanged(GameItem item, int modules, MachineryButton minus_button, MachineryButton plus_button, MachineryText temp_control)
        {
            switch (modules)
                {
                    case 0:
                        minus_button.Hide();
                        plus_button.Hide();

                        item.ModifyTag("CURRENT_TARGET_TEMP", (tag) => tag.SetInt(99));
                        temp_control.SetText(MetaHelper.FormatTemperature(99));
                        break;
                    case 1:
                        minus_button.Hide();
                        plus_button.Hide();

                        item.ModifyTag("CURRENT_TARGET_TEMP", (tag) => tag.SetInt(160));
                        temp_control.SetText(MetaHelper.FormatTemperature(99));
                        break;
                    case 2:
                    case 3:
                        minus_button.Show();
                        plus_button.Show();
                        break;
                }
        }

        static void Postfix(GameItem __result)
        {
            if (!ModEntry.bool_configs["optimize_heating_plate"].Value) return;

            // First, access all the window content and store it for later
            PixelWindow window = __result.contentWindow;
            MachineryPanelRow panel_row = (MachineryPanelRow) window.childElement;

            MachineryPanel module_panel = ((List<MachineryPanel>)panel_row.Panels).Find((panel) => panel.role == "module");
            GameGridInventory module_inventory = (GameGridInventory) ((MachineryIntake) module_panel.content).content;

            MachineryPanel container_panel = ((List<MachineryPanel>) panel_row.Panels).Find((panel) => panel.role == "container");
            GameSlotInventory container_slot = (GameSlotInventory) ((MachineryIntake) container_panel.content).content;

            MachineryPanel temp_label_panel = ((List<MachineryPanel>) panel_row.Panels).Find((panel) => panel.role == "temp");
            MachineryText temp_label = (MachineryText) temp_label_panel.content;

            MachineryPanel target_panel = ((List<MachineryPanel>) panel_row.Panels).Find((panel) => panel.role == "target");
            MachineryStack target_stack = (MachineryStack) target_panel.content;

            // A bit fragile, but should still work consistently
            MachineryButton minus_button = (MachineryButton) target_stack.elements[0];
            MachineryText temp_control = (MachineryText) target_stack.elements[1];
            MachineryButton plus_button = (MachineryButton) target_stack.elements[2];
            
            ModulesChanged(__result, 0, minus_button, plus_button, temp_control);

            // Instead of updating based on the number of modules every second, only update when modules are added or removed
            module_inventory.onSlotAddItemEndFunc = delegate (GameItem item, GameInventory _, SlotMarker _)
            {
                if (!item.IsTag("MODULE_TAG")) return;

                int num_modules = __result.ReadTagInt("CHEMICAL_MACHINE_UPGRADE_COUNT") + 1;
                ModuleHelper.SetModuleStuck(item);
                __result.ModifyTag("CHEMICAL_MACHINE_UPGRADE_COUNT", (tag) => tag.SetInt(num_modules));

                ModulesChanged(__result, num_modules, minus_button, plus_button, temp_control);
            };

            module_inventory.onSlotRemoveItemEndFunc = delegate (GameItem item, GameInventory _, SlotMarker _)
            {
                if (!item.IsTag("MODULE_TAG")) return;

                int num_modules = __result.ReadTagInt("CHEMICAL_MACHINE_UPGRADE_COUNT") - 1;
                __result.ModifyTag("CHEMICAL_MACHINE_UPGRADE_COUNT", (tag) => tag.SetInt(num_modules));

                ModulesChanged(__result, num_modules, minus_button, plus_button, temp_control);
            };

            __result.onOneSecondItemFunc = (item, _, _) => OneSecondHeatingPlate(item, container_slot, window, temp_label);
        }
    }
}