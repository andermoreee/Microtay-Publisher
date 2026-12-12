// Microtay pubbridge: turns libmspub's librevenge drawing callbacks into a JSON event stream.
#include "pubbridge.h"
#include <cstdio>
#include <cstdlib>
#include <cstring>
#include <string>
#include <librevenge/librevenge.h>
#include <librevenge-stream/librevenge-stream.h>
#include <libmspub/libmspub.h>

namespace {
using librevenge::RVNGPropertyList;
using librevenge::RVNGPropertyListVector;

void jsonString(std::string &out, const char *s)
{
    out += '"';
    for (const unsigned char *p = reinterpret_cast<const unsigned char *>(s); *p; ++p)
    {
        switch (*p)
        {
        case '"': out += "\\\""; break;
        case '\\': out += "\\\\"; break;
        case '\n': out += "\\n"; break;
        case '\r': out += "\\r"; break;
        case '\t': out += "\\t"; break;
        default:
            if (*p < 0x20) { char b[8]; std::snprintf(b, sizeof b, "\\u%04x", *p); out += b; }
            else out += static_cast<char>(*p); // UTF-8 passes through unchanged
        }
    }
    out += '"';
}

void jsonPropList(std::string &out, const RVNGPropertyList &pl);

void jsonVector(std::string &out, const RVNGPropertyListVector &v)
{
    out += '[';
    for (unsigned long i = 0; i < v.count(); ++i) { if (i) out += ','; jsonPropList(out, v[i]); }
    out += ']';
}

void jsonPropList(std::string &out, const RVNGPropertyList &pl)
{
    out += '{';
    bool first = true;
    RVNGPropertyList::Iter it(pl);
    for (it.rewind(); it.next();)
    {
        if (!first) out += ',';
        first = false;
        jsonString(out, it.key());
        out += ':';
        if (it.child()) jsonVector(out, *it.child());
        else if (it()) jsonString(out, it()->getStr().cstr());
        else out += "null";
    }
    out += '}';
}

class JsonPainter : public librevenge::RVNGDrawingInterface
{
public:
    std::string out = "[";
private:
    bool first = true;
    void begin(const char *op) { if (!first) out += ",\n"; first = false; out += "{\"op\":\""; out += op; out += '"'; }
    void ev(const char *op) { begin(op); out += '}'; }
    void ev(const char *op, const RVNGPropertyList &pl) { begin(op); out += ",\"p\":"; jsonPropList(out, pl); out += '}'; }
public:
#define EV_P(name) void name(const RVNGPropertyList &pl) override { ev(#name, pl); }
#define EV_0(name) void name() override { ev(#name); }
    EV_P(startDocument) EV_0(endDocument) EV_P(setDocumentMetaData) EV_P(defineEmbeddedFont)
    EV_P(startPage) EV_0(endPage) EV_P(startMasterPage) EV_0(endMasterPage) EV_P(setStyle)
    EV_P(startLayer) EV_0(endLayer) EV_P(startEmbeddedGraphics) EV_0(endEmbeddedGraphics)
    EV_P(openGroup) EV_0(closeGroup) EV_P(drawRectangle) EV_P(drawEllipse) EV_P(drawPolygon)
    EV_P(drawPolyline) EV_P(drawPath) EV_P(drawGraphicObject) EV_P(drawConnector)
    EV_P(startTextObject) EV_0(endTextObject) EV_P(startTableObject) EV_P(openTableRow) EV_0(closeTableRow)
    EV_P(openTableCell) EV_0(closeTableCell) EV_P(insertCoveredTableCell) EV_0(endTableObject)
    EV_0(insertTab) EV_0(insertSpace) EV_0(insertLineBreak) EV_P(insertField)
    EV_P(openOrderedListLevel) EV_P(openUnorderedListLevel) EV_0(closeOrderedListLevel) EV_0(closeUnorderedListLevel)
    EV_P(openListElement) EV_0(closeListElement) EV_P(defineParagraphStyle) EV_P(openParagraph) EV_0(closeParagraph)
    EV_P(defineCharacterStyle) EV_P(openSpan) EV_0(closeSpan) EV_P(openLink) EV_0(closeLink)
#undef EV_P
#undef EV_0
    void insertText(const librevenge::RVNGString &text) override
    {
        begin("insertText"); out += ",\"text\":"; jsonString(out, text.cstr()); out += '}';
    }
};
} // namespace

extern "C" {
MTP_API int mtp_pub_bridge_version(void) { return 3; }

MTP_API int mtp_pub_is_supported(const unsigned char *data, size_t size)
{
    if (!data || size == 0 || size > 0xFFFFFFFFu) return 0;
    try
    {
        librevenge::RVNGStringStream in(data, static_cast<unsigned>(size));
        return libmspub::MSPUBDocument::isSupported(&in) ? 1 : 0;
    }
    catch (...) { return 0; }
}

MTP_API char *mtp_pub_to_json(const unsigned char *data, size_t size, int *status)
{
    int dummy;
    if (!status) status = &dummy;
    *status = MTP_PUB_INTERNAL_ERROR;
    if (!data || size == 0 || size > 0xFFFFFFFFu) { *status = MTP_PUB_UNSUPPORTED; return nullptr; }
    try
    {
        librevenge::RVNGStringStream in(data, static_cast<unsigned>(size));
        if (!libmspub::MSPUBDocument::isSupported(&in)) { *status = MTP_PUB_UNSUPPORTED; return nullptr; }
        JsonPainter painter;
        // libmspub may report failure after it has already emitted most of the document; keep what it gave
        // and let the caller decide (shown to the user as a partial import), rather than discarding it.
        const bool parsed = libmspub::MSPUBDocument::parse(&in, &painter);
        painter.out += "]";
        char *result = static_cast<char *>(std::malloc(painter.out.size() + 1));
        if (!result) return nullptr;
        std::memcpy(result, painter.out.c_str(), painter.out.size() + 1);
        *status = parsed ? MTP_PUB_OK : MTP_PUB_PARSE_FAILED;
        return result;
    }
    catch (...) { return nullptr; }
}

MTP_API void mtp_pub_free(char *p) { std::free(p); }
}
