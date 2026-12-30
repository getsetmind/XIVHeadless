// ReShade's Windows front end. Only replace the primary rendering surface
// registered by the opted-in client itself. Leave dialog windows, owner
// windows, system windows, input and all other window classes alone.
extern "C" HWND WINAPI XIVSurfaceCreateA(DWORD ex, LPCSTR cls, LPCSTR title, DWORD style,
        int x, int y, int width, int height, HWND parent, HMENU menu, HINSTANCE instance, LPVOID data) {
    if (xiv::surface::requested(cls,instance,parent) && !(style & WS_CHILD)) {
        const HWND result = xiv::surface::acquire(width,height);
        reshade::log::message(reshade::log::level::info,"XIVHeadless: requested windowless FFXIVGAME surface (A), allocated=%d.",result!=nullptr);
        return result;
    }
    return reshade::hooks::call(XIVSurfaceCreateA)(ex,cls,title,style,x,y,width,height,parent,menu,instance,data);
}
extern "C" HWND WINAPI XIVSurfaceCreateW(DWORD ex, LPCWSTR cls, LPCWSTR title, DWORD style,
        int x, int y, int width, int height, HWND parent, HMENU menu, HINSTANCE instance, LPVOID data) {
    if (xiv::surface::requested(cls,instance,parent) && !(style & WS_CHILD)) {
        const HWND result = xiv::surface::acquire(width,height);
        reshade::log::message(reshade::log::level::info,"XIVHeadless: requested windowless FFXIVGAME surface (W), allocated=%d.",result!=nullptr);
        return result;
    }
    return reshade::hooks::call(XIVSurfaceCreateW)(ex,cls,title,style,x,y,width,height,parent,menu,instance,data);
}
extern "C" BOOL WINAPI XIVSurfaceClientRect(HWND hwnd, LPRECT rect) {
    if (xiv::surface::geometry(hwnd,rect)) return TRUE;
    return reshade::hooks::call(XIVSurfaceClientRect)(hwnd,rect);
}
extern "C" BOOL WINAPI XIVSurfaceWindowRect(HWND hwnd, LPRECT rect) {
    if (xiv::surface::geometry(hwnd,rect)) return TRUE;
    return reshade::hooks::call(XIVSurfaceWindowRect)(hwnd,rect);
}
