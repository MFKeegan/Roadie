local config = require("roadie.config")

local M = {}

local function emit(level, fmt, ...)
    local ok, msg = pcall(string.format, fmt, ...)
    if not ok then msg = tostring(fmt) end
    print(string.format("[Roadie] [%s] %s\n", level, msg))
end

function M.info(fmt, ...) emit("INFO", fmt, ...) end
function M.warn(fmt, ...) emit("WARN", fmt, ...) end
function M.error(fmt, ...) emit("ERROR", fmt, ...) end
function M.debug(fmt, ...)
    if config.debug then emit("DEBUG", fmt, ...) end
end

return M
