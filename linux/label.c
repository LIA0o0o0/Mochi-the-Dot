#include <pango/pangocairo.h>
#include <math.h>

// Draw a single UTF-8 line. libgdiplus can truncate CJK strings at the
// first opportunity for a line break, even inside a wide NoWrap rectangle.
int mochi_label(unsigned char *pixels, int width, int height, int stride,
                const char *text, double size, unsigned int rgb, int bold, int left)
{
    cairo_surface_t *surface = cairo_image_surface_create_for_data(
        pixels, CAIRO_FORMAT_ARGB32, width, height, stride);
    cairo_t *cr = cairo_create(surface);
    cairo_set_operator(cr, CAIRO_OPERATOR_CLEAR);
    cairo_paint(cr);
    cairo_set_operator(cr, CAIRO_OPERATOR_OVER);

    PangoLayout *layout = pango_cairo_create_layout(cr);
    PangoFontDescription *face = pango_font_description_new();
    pango_font_description_set_family(face, "Mochi UI");
    pango_font_description_set_weight(face, bold ? PANGO_WEIGHT_BOLD : PANGO_WEIGHT_NORMAL);
    pango_font_description_set_absolute_size(face, size * PANGO_SCALE);
    pango_layout_set_font_description(layout, face);
    pango_layout_set_single_paragraph_mode(layout, TRUE);
    pango_layout_set_width(layout, -1);
    pango_layout_set_text(layout, text, -1);
    PangoRectangle logical;
    pango_layout_get_pixel_extents(layout, NULL, &logical);
    cairo_set_source_rgb(cr, ((rgb >> 16) & 255) / 255., ((rgb >> 8) & 255) / 255., (rgb & 255) / 255.);
    cairo_move_to(cr, (left ? 0 : round((width - logical.width) * .5)) - logical.x,
                  round((height - logical.height) * .5) - logical.y);
    pango_cairo_show_layout(cr, layout);
    cairo_surface_flush(surface);
    int ok = cairo_status(cr) == CAIRO_STATUS_SUCCESS &&
        cairo_surface_status(surface) == CAIRO_STATUS_SUCCESS &&
        pango_layout_get_unknown_glyphs_count(layout) == 0;
    pango_font_description_free(face);
    g_object_unref(layout);
    cairo_destroy(cr);
    cairo_surface_destroy(surface);
    return ok;
}
