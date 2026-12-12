/* Microtay pubbridge: C ABI over libmspub.
 * The importer receives everything libmspub reports, as a JSON array of drawing events:
 *   [{"op":"startPage","p":{"svg:width":"8.5in",...}}, {"op":"insertText","text":"..."}, ...]
 * Property values are librevenge's own string form (units kept, e.g. "0.5in", "12pt"; binary data as base64).
 * Strings returned by this library must be released with mtp_pub_free. */
#ifndef MTP_PUBBRIDGE_H
#define MTP_PUBBRIDGE_H
#include <stddef.h>
#ifdef _WIN32
#  define MTP_API __declspec(dllexport)
#else
#  define MTP_API __attribute__((visibility("default")))
#endif
#ifdef __cplusplus
extern "C" {
#endif
#define MTP_PUB_OK 0
#define MTP_PUB_UNSUPPORTED 1   /* not a Publisher file libmspub can read */
#define MTP_PUB_PARSE_FAILED 2  /* recognised, parsing reported failure; any events produced are still returned (partial) */
#define MTP_PUB_INTERNAL_ERROR 3

MTP_API int mtp_pub_bridge_version(void);
MTP_API int mtp_pub_is_supported(const unsigned char *data, size_t size);
/* Returns a UTF-8 JSON string (or NULL) and sets *status. With MTP_PUB_PARSE_FAILED the JSON holds the partial result. */
MTP_API char *mtp_pub_to_json(const unsigned char *data, size_t size, int *status);
MTP_API void mtp_pub_free(char *p);
#ifdef __cplusplus
}
#endif
#endif
