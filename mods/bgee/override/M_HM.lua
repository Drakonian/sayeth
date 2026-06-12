-- HearMe TTS Mod for Baldur's Gate: Enhanced Edition
-- Tests available file-writing methods in BG:EE's Lua sandbox

-- Test 1: Try package.loadlib to load a C DLL
local ok1, err1 = pcall(function()
    if package and package.loadlib then
        Infinity_Log("[HEARME] package.loadlib is available")
    end
end)

-- Test 2: Try os.execute
local ok2, err2 = pcall(function()
    if os and os.execute then
        Infinity_Log("[HEARME] os.execute is available")
    else
        Infinity_Log("[HEARME] os is nil or os.execute is nil")
    end
end)

-- Test 3: Try io
local ok3, err3 = pcall(function()
    if io and io.open then
        Infinity_Log("[HEARME] io.open is available")
    else
        Infinity_Log("[HEARME] io is nil")
    end
end)

-- Test 4: Try require
local ok4, err4 = pcall(function()
    if require then
        Infinity_Log("[HEARME] require is available")
    end
end)

-- Test 5: Try debug library
local ok5, err5 = pcall(function()
    if debug then
        Infinity_Log("[HEARME] debug library is available")
    end
end)

-- Test 6: Try ffi (LuaJIT)
local ok6, err6 = pcall(function()
    if ffi then
        Infinity_Log("[HEARME] ffi is available")
    end
end)

Infinity_Log("[HEARME] Sandbox probe complete")
