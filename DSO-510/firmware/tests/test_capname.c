#include "test.h"
#include "capname.h"

void test_capname(void) {
    char b[13];
    CHECK_EQ(capname_number("CAP0001.ADH"), 1);
    CHECK_EQ(capname_number("CAP0042.ADH"), 42);
    CHECK_EQ(capname_number("CAP9999.ADH"), 9999);
    CHECK_EQ(capname_number("cap0042.adh"), 42);              /* case-insensitive */
    CHECK_EQ(capname_number("CAP0042.TXT"), -1);
    CHECK_EQ(capname_number("CAP042.ADH"), -1);
    CHECK_EQ(capname_number("CAPX042.ADH"), -1);
    CHECK_EQ(capname_number("LOG0042.ADH"), -1);
    CHECK_EQ(capname_number("CAP00420.ADH"), -1);
    CHECK_EQ(capname_number(""), -1);
    capname_make(b, 7);    CHECK_STR(b, "CAP0007.ADH");
    capname_make(b, 1234); CHECK_STR(b, "CAP1234.ADH");
    capname_make(b, 9999); CHECK_STR(b, "CAP9999.ADH");
    CHECK_EQ(capname_next(0), 1);
    CHECK_EQ(capname_next(41), 42);
    CHECK_EQ(capname_next(9998), 9999);
    CHECK_EQ(capname_next(9999), -1);                         /* exhausted */
}
