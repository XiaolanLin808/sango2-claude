// Renders single glyphs with CoreText (PingFang SC) for the in-game text overlay. Unity's own OS-font
// loader on iOS cannot reach the simplified-Chinese face inside PingFang.ttc, so glyphs come from here.
#import <CoreText/CoreText.h>
#import <Foundation/Foundation.h>

static NSMutableDictionary<NSNumber*, id>* sFonts;

static CTFontRef FontFor(int px)
{
    if (!sFonts) sFonts = [NSMutableDictionary new];
    id f = sFonts[@(px)];
    if (!f)
    {
        CTFontRef font = CTFontCreateWithName(CFSTR("PingFangSC-Regular"), (CGFloat)px, NULL);
        if (!font) return NULL;
        f = (__bridge_transfer id)font;
        sFonts[@(px)] = f;
    }
    return (__bridge CTFontRef)f;
}

// Draws character ch at px pixels into buf (alpha, top row first, stride = width).
// m receives { minX, minY, width, height, advance } in pixels, y up from the baseline. Returns 1 when the
// font has the character (an empty glyph such as a space returns 1 with width 0), 0 otherwise.
extern "C" int Sango2_RenderGlyph(int ch, int px, unsigned char* buf, int cap, float* m)
{
    CTFontRef base = FontFor(px);
    if (!base) return 0;
    UniChar c = (UniChar)ch; CGGlyph g = 0;
    CTFontRef font = base, fallback = NULL;
    if (!CTFontGetGlyphsForCharacters(base, &c, &g, 1) || g == 0)
    {
        // Symbols PingFang lacks (bullets, arrows): the system cascade picks a font that has them.
        CFStringRef s = CFStringCreateWithCharacters(NULL, &c, 1);
        fallback = CTFontCreateForString(base, s, CFRangeMake(0, 1));
        CFRelease(s);
        if (!fallback || !CTFontGetGlyphsForCharacters(fallback, &c, &g, 1) || g == 0) { if (fallback) CFRelease(fallback); return 0; }
        font = fallback;
    }
    CGRect bb = CTFontGetBoundingRectsForGlyphs(font, kCTFontOrientationDefault, &g, NULL, 1);
    CGSize adv; CTFontGetAdvancesForGlyphs(font, kCTFontOrientationDefault, &g, &adv, 1);
    int x0 = (int)floor(bb.origin.x) - 1, y0 = (int)floor(bb.origin.y) - 1;
    int w = (int)ceil(bb.origin.x + bb.size.width) - x0 + 1, h = (int)ceil(bb.origin.y + bb.size.height) - y0 + 1;
    if (bb.size.width <= 0 || bb.size.height <= 0) { w = 0; h = 0; }
    if (w > cap) w = cap;
    if (h > cap) h = cap;
    m[0] = x0; m[1] = y0; m[2] = w; m[3] = h; m[4] = (float)adv.width;
    if (w == 0 || h == 0) { if (fallback) CFRelease(fallback); return 1; }
    memset(buf, 0, (size_t)w * h);
    CGContextRef ctx = CGBitmapContextCreate(buf, w, h, 8, w, NULL, (CGBitmapInfo)kCGImageAlphaOnly);
    if (!ctx) { if (fallback) CFRelease(fallback); return 0; }
    CGContextSetAllowsAntialiasing(ctx, true);
    CGContextSetShouldAntialias(ctx, true);
    CGPoint pos = CGPointMake(-x0, -y0);
    CTFontDrawGlyphs(font, &g, &pos, 1, ctx);
    CGContextRelease(ctx);
    if (fallback) CFRelease(fallback);
    return 1;
}
