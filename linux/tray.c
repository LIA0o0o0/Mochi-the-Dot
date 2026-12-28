// X11 tray for Ubuntu's AppIndicator extension. The service lives on the
// application's session-bus connection, so it goes away with the process.
// No GTK initialization or extra event thread is required by the caller.
#include <gio/gio.h>
#include <gdk-pixbuf/gdk-pixbuf.h>
#include <string.h>

#define ITEM "org.kde.StatusNotifierItem"
#define WATCH "org.kde.StatusNotifierWatcher"
#define MENU "com.canonical.dbusmenu"
#define PROP(name, type) "<property name='" name "' type='" type "' access='read'/>"
#define IN(type) "<arg type='" type "' direction='in'/>"
#define OUT(type) "<arg type='" type "' direction='out'/>"
#define METHOD(name, args) "<method name='" name "'>" args "</method>"
#define SIGNAL(name, args) "<signal name='" name "'>" args "</signal>"

static const char schema[] =
    "<node><interface name='" ITEM "'>"
    PROP("Category","s") PROP("Id","s") PROP("Title","s") PROP("Status","s")
    PROP("WindowId","i") PROP("IconName","s") PROP("IconPixmap","a(iiay)")
    PROP("OverlayIconName","s") PROP("OverlayIconPixmap","a(iiay)")
    PROP("AttentionIconName","s") PROP("AttentionIconPixmap","a(iiay)")
    PROP("AttentionMovieName","s") PROP("ToolTip","(sa(iiay)ss)")
    PROP("ItemIsMenu","b") PROP("Menu","o")
    METHOD("Activate",IN("i") IN("i"))
    METHOD("SecondaryActivate",IN("i") IN("i"))
    METHOD("ContextMenu",IN("i") IN("i"))
    METHOD("Scroll",IN("i") IN("s"))
    SIGNAL("NewToolTip","")
    "</interface><interface name='" MENU "'>"
    PROP("Version","u") PROP("TextDirection","s") PROP("Status","s") PROP("IconThemePath","as")
    METHOD("GetLayout",IN("i") IN("i") IN("as") OUT("u") OUT("(ia{sv}av)"))
    METHOD("GetGroupProperties",IN("ai") IN("as") OUT("a(ia{sv})"))
    METHOD("GetProperty",IN("i") IN("s") OUT("v"))
    METHOD("Event",IN("i") IN("s") IN("v") IN("u"))
    METHOD("EventGroup",IN("a(isvu)") OUT("ai"))
    METHOD("AboutToShow",IN("i") OUT("b"))
    METHOD("AboutToShowGroup",IN("ai") OUT("ai") OUT("ai"))
    SIGNAL("LayoutUpdated",OUT("u") OUT("i"))
    SIGNAL("ItemsPropertiesUpdated",OUT("a(ia{sv})") OUT("a(ias)"))
    "</interface></node>";

static GMainContext *context;
static GDBusConnection *bus;
static GVariant *icon;
static gboolean paused;
static guint revision=1;
static int action;

static GVariant *load_icon(const char *path)
{
    GVariantBuilder list;
    g_variant_builder_init(&list,G_VARIANT_TYPE("a(iiay)"));
    GdkPixbuf *pix=path ? gdk_pixbuf_new_from_file_at_size(path,48,48,NULL) : NULL;
    if (pix) {
        int width=gdk_pixbuf_get_width(pix), height=gdk_pixbuf_get_height(pix);
        int stride=gdk_pixbuf_get_rowstride(pix), channels=gdk_pixbuf_get_n_channels(pix);
        const guint8 *src=gdk_pixbuf_read_pixels(pix);
        guint8 *argb=g_malloc(4*width*height), *out=argb;
        // StatusNotifierItem transports unpremultiplied ARGB in network order.
        for (int y=0;y<height;++y) {
            const guint8 *row=src+y*stride;
            for (int x=0;x<width;++x,row+=channels) {
                *out++=channels==4 ? row[3] : 255;
                *out++=row[0]; *out++=row[1]; *out++=row[2];
            }
        }
        GVariant *pixels=g_variant_new_from_data(G_VARIANT_TYPE("ay"),argb,4*width*height,TRUE,g_free,argb);
        g_variant_builder_add(&list,"(ii@ay)",width,height,pixels);
        g_object_unref(pix);
    }
    return g_variant_ref_sink(g_variant_builder_end(&list));
}

static GVariant *property(GDBusConnection *connection,const char *sender,const char *path,
                          const char *iface,const char *name,GError **error,gpointer data)
{
    (void)connection; (void)sender; (void)path; (void)error; (void)data;
    if (!strcmp(iface,MENU)) {
        if (!strcmp(name,"Version")) return g_variant_new_uint32(4);
        if (!strcmp(name,"TextDirection")) return g_variant_new_string("ltr");
        if (!strcmp(name,"IconThemePath")) return g_variant_new_strv(NULL,0);
        return g_variant_new_string("normal");
    }
    if (!strcmp(name,"Category")) return g_variant_new_string("ApplicationStatus");
    if (!strcmp(name,"Id")) return g_variant_new_string("mochi-cursor");
    if (!strcmp(name,"Title")) return g_variant_new_string("Mochi & the Dot");
    if (!strcmp(name,"Status")) return g_variant_new_string("Active");
    if (!strcmp(name,"WindowId")) return g_variant_new_int32(0);
    if (!strcmp(name,"Menu")) return g_variant_new_object_path("/Menu");
    if (!strcmp(name,"ItemIsMenu")) return g_variant_new_boolean(TRUE);
    if (!strcmp(name,"IconPixmap")) return g_variant_ref(icon);
    if (!strcmp(name,"IconName") && !g_variant_n_children(icon)) return g_variant_new_string("input-mouse");
    if (g_str_has_suffix(name,"Pixmap")) return g_variant_new_array(G_VARIANT_TYPE("(iiay)"),NULL,0);
    if (!strcmp(name,"ToolTip")) return g_variant_new("(sa(iiay)ss)","",NULL,"Mochi & the Dot",paused?"已暫停":"");
    return g_variant_new_string("");
}

static GVariant *fields(int id)
{
    GVariantBuilder props;
    g_variant_builder_init(&props,G_VARIANT_TYPE_VARDICT);
    if (id==0)
        g_variant_builder_add(&props,"{sv}","children-display",g_variant_new_string("submenu"));
    else {
        const char *label=id==1 ? "開啟設定" : id==2 ? (paused?"繼續陪伴":"暫停") : "結束糯米貓";
        g_variant_builder_add(&props,"{sv}","label",g_variant_new_string(label));
        g_variant_builder_add(&props,"{sv}","enabled",g_variant_new_boolean(TRUE));
        g_variant_builder_add(&props,"{sv}","visible",g_variant_new_boolean(TRUE));
    }
    return g_variant_builder_end(&props);
}

static GVariant *layout(int id,int depth)
{
    GVariantBuilder children;
    g_variant_builder_init(&children,G_VARIANT_TYPE("av"));
    if (id==0 && depth!=0)
        for (int i=1;i<=3;++i) g_variant_builder_add(&children,"v",layout(i,0));
    return g_variant_new("(i@a{sv}av)",id,fields(id),&children);
}

static void click(GVariant *params)
{
    gint id;
    const char *event;
    g_variant_get_child(params,0,"i",&id);
    g_variant_get_child(params,1,"&s",&event);
    if (id>=1 && id<=3 && !strcmp(event,"clicked")) action=id;
}

static void method(GDBusConnection *connection,const char *sender,const char *path,const char *iface,
                   const char *name,GVariant *params,GDBusMethodInvocation *call,gpointer data)
{
    (void)connection; (void)sender; (void)path; (void)iface; (void)data;
    GVariant *reply=NULL;
    if (!strcmp(name,"GetLayout")) {
        gint id,depth;
        g_variant_get_child(params,0,"i",&id);
        g_variant_get_child(params,1,"i",&depth);
        if (id<0 || id>3) {
            g_dbus_method_invocation_return_error_literal(call,G_DBUS_ERROR,G_DBUS_ERROR_INVALID_ARGS,"Unknown menu item");
            return;
        }
        reply=g_variant_new("(u@(ia{sv}av))",revision,layout(id,depth));
    } else if (!strcmp(name,"GetGroupProperties")) {
        GVariantBuilder items;
        g_variant_builder_init(&items,G_VARIANT_TYPE("a(ia{sv})"));
        GVariant *ids=g_variant_get_child_value(params,0);
        gsize count;
        const gint32 *values=g_variant_get_fixed_array(ids,&count,sizeof(gint32));
        for (gsize i=0;i<(count?count:4);++i) {
            int id=count?values[i]:(int)i;
            if (id>=0 && id<=3) g_variant_builder_add(&items,"(i@a{sv})",id,fields(id));
        }
        g_variant_unref(ids);
        reply=g_variant_new("(a(ia{sv}))",&items);
    } else if (!strcmp(name,"GetProperty")) {
        gint id;
        const char *key;
        g_variant_get(params,"(i&s)",&id,&key);
        GVariant *props=g_variant_ref_sink(fields(id));
        GVariant *value=g_variant_lookup_value(props,key,NULL);
        g_variant_unref(props);
        if (!value) {
            g_dbus_method_invocation_return_error_literal(call,G_DBUS_ERROR,G_DBUS_ERROR_INVALID_ARGS,"Unknown property");
            return;
        }
        reply=g_variant_new("(v)",value);
        g_variant_unref(value);
    } else if (!strcmp(name,"Event")) click(params);
    else if (!strcmp(name,"EventGroup")) {
        GVariant *events=g_variant_get_child_value(params,0);
        for (gsize i=0;i<g_variant_n_children(events);++i) {
            GVariant *ev=g_variant_get_child_value(events,i);
            click(ev);
            g_variant_unref(ev);
        }
        g_variant_unref(events);
        reply=g_variant_new("(ai)",NULL);
    } else if (!strcmp(name,"AboutToShow")) reply=g_variant_new("(b)",FALSE);
    else if (!strcmp(name,"AboutToShowGroup")) reply=g_variant_new("(aiai)",NULL,NULL);
    else if (!strcmp(name,"Activate")) action=1;
    else if (!strcmp(name,"SecondaryActivate")) action=2;
    g_dbus_method_invocation_return_value(call,reply);
}

static const GDBusInterfaceVTable vtable={ .method_call=method, .get_property=property };

static void register_tray(GDBusConnection *connection,const char *name,const char *owner,gpointer data)
{
    (void)name; (void)data;
    // Path registration uses our unique sender name. Re-register after
    // GNOME Shell or the panel extension is restarted.
    g_dbus_connection_call(connection,owner,"/StatusNotifierWatcher",WATCH,"RegisterStatusNotifierItem",
        g_variant_new("(s)","/StatusNotifierItem"),NULL,G_DBUS_CALL_FLAGS_NONE,2500,NULL,NULL,NULL);
}

static void connected(GObject *source,GAsyncResult *result,gpointer data)
{
    (void)source; (void)data;
    bus=g_bus_get_finish(result,NULL);
    if (!bus) return;
    g_dbus_connection_set_exit_on_close(bus,FALSE);
    GDBusNodeInfo *node=g_dbus_node_info_new_for_xml(schema,NULL);
    if (!node) return;
    guint item=g_dbus_connection_register_object(bus,"/StatusNotifierItem",node->interfaces[0],&vtable,NULL,NULL,NULL);
    guint menu=g_dbus_connection_register_object(bus,"/Menu",node->interfaces[1],&vtable,NULL,NULL,NULL);
    g_dbus_node_info_unref(node);
    if (item && menu)
        g_bus_watch_name_on_connection(bus,WATCH,G_BUS_NAME_WATCHER_FLAGS_NONE,register_tray,NULL,NULL,NULL);
}

// Called by the Linux UI thread. A closed or absent bus must not stop cursor
// rendering. Bound dispatch per poll so a busy panel cannot stall the UI.
int mochi_tray_poll(const char *icon_path,int is_paused)
{
    if (!context) {
        if (!g_getenv("DBUS_SESSION_BUS_ADDRESS")) return 0;
        context=g_main_context_new();
        icon=load_icon(icon_path);
        paused=!!is_paused;
        g_main_context_push_thread_default(context);
        g_bus_get(G_BUS_TYPE_SESSION,NULL,connected,NULL);
    } else g_main_context_push_thread_default(context);
    if (paused!=!!is_paused) {
        paused=!!is_paused;
        if (bus && !g_dbus_connection_is_closed(bus)) {
            g_dbus_connection_emit_signal(bus,NULL,"/Menu",MENU,"LayoutUpdated",
                g_variant_new("(ui)",++revision,0),NULL);
            g_dbus_connection_emit_signal(bus,NULL,"/StatusNotifierItem",ITEM,"NewToolTip",NULL,NULL);
        }
    }
    for (int i=0;i<20 && !action;++i)
        if (!g_main_context_iteration(context,FALSE)) break;
    g_main_context_pop_thread_default(context);
    int result=action;
    action=0;
    return result;
}
