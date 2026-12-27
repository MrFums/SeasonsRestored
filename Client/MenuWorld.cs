using System;
using System.Runtime.InteropServices;
using EFT;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes;

namespace SeasonsRestored.Client
{
    // The hideout and a visit to a trader have a GameWorld too, and the trader's stays the current one after you leave. They
    // are no raids: no season, no snow. Their type alone doesn't tell: with Fika installed they come out as the raid's own
    // ClientLocalGameWorld, so the world is also compared with the ones the game's two controllers hold.
    internal static class MenuWorld
    {
        private static IntPtr _traderField, _hideoutField;

        internal static bool Is(GameWorld world)
        {
            if (world.TryCast<HideoutGameWorld>() != null || world.TryCast<NarrateGameWorld>() != null)
            {
                return true;
            }

            if (!TarkovApplication.Exist(out var app) || app == null)
            {
                return false;
            }

            return world.Pointer == Held<TarkovApplication.NarrateController>(app.NarrateControllerAccess, "_gameWorld", ref _traderField)
                   || world.Pointer == Held<TarkovApplication.HideoutController.HideoutGameLoader>(app.HideoutControllerAccess?._hideoutGameLoader, "_hideoutGameWorld", ref _hideoutField);
        }

        // read by its pointer: the field's declared type isn't what it holds with Fika installed
        private static IntPtr Held<T>(Il2CppObjectBase holder, string name, ref IntPtr field)
        {
            if (holder == null)
            {
                return IntPtr.Zero;
            }

            if (field == IntPtr.Zero)
            {
                field = IL2CPP.GetIl2CppField(Il2CppClassPointerStore<T>.NativeClassPtr, name);
            }

            return field == IntPtr.Zero ? IntPtr.Zero : Marshal.ReadIntPtr(holder.Pointer + (int)IL2CPP.il2cpp_field_get_offset(field));
        }
    }
}
