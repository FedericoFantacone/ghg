#include <amxmodx>

#define PLUGIN "GHG AntiCheat"

public plugin_init()
{
    register_plugin("GHG Pause Registrar", "1.0.0", "Gran Hermano Gaming")
}

public plugin_cfg()
{
    if (is_plugin_loaded("Pause Plugins") != -1)
        server_cmd("amx_pausecfg add ^"%s^"", PLUGIN)
}
