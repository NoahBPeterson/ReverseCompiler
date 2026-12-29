using System.Text.RegularExpressions;

/// <summary>parameters and return type of the functions of the C runtime library that a program imports by a plain name, which tells nothing about them.  From the published interface of the C library</summary>
public static class rccrt {
    const string DECLS =
        "int memcmp(void *,void *,size_t); void * memcpy(void *,void *,size_t); void * memmove(void *,void *,size_t); void * memset(void *,int,size_t); void * memchr(void *,int,size_t); " +
        "int _memicmp(void *,void *,size_t); size_t strlen(char *); size_t strnlen(char *,size_t); int strcmp(char *,char *); int strncmp(char *,char *,size_t); int _stricmp(char *,char *); " +
        "int _strnicmp(char *,char *,size_t); int strcoll(char *,char *); char * strcpy(char *,char *); char * strncpy(char *,char *,size_t); char * strcat(char *,char *); char * strncat(char *,char *,size_t); " +
        "int strcpy_s(char *,size_t,char *); int strcat_s(char *,size_t,char *); int strncpy_s(char *,size_t,char *,size_t); int memcpy_s(void *,size_t,void *,size_t); int memmove_s(void *,size_t,void *,size_t); " +
        "char * strchr(char *,int); char * strrchr(char *,int); char * strstr(char *,char *); char * strpbrk(char *,char *); size_t strcspn(char *,char *); size_t strspn(char *,char *); char * strtok(char *,char *); " +
        "char * strerror(int); char * _strdup(char *); double strtod(char *,char * *); long strtol(char *,char * *,int); unsigned long strtoul(char *,char * *,int); double atof(char *); int atoi(char *); " +
        "long atol(char *); __int64 _atoi64(char *); int _i64toa_s(__int64,char *,size_t,int); void * malloc(size_t); void * calloc(size_t,size_t); void * realloc(void *,size_t); void free(void *); " +
        "void * _aligned_malloc(size_t,size_t); void _aligned_free(void *); void qsort(void *,size_t,size_t,void *); void exit(int); void abort(void); double acos(double); double asin(double); double atan(double); " +
        "double atan2(double,double); double ceil(double); double cos(double); double cosh(double); double exp(double); double floor(double); double fmod(double,double); double log(double); double log10(double); " +
        "double pow(double,double); double sin(double); double sinh(double); double sqrt(double); double tan(double); double tanh(double); double _hypot(double,double); int _finite(double); int _isnan(double); " +
        "int _fpclass(double); float acosf(float); float asinf(float); float atanf(float); float atan2f(float,float); float ceilf(float); float cosf(float); float expf(float); float floorf(float); " +
        "float fmodf(float,float); float logf(float); float log10f(float); float powf(float,float); float sinf(float); float sqrtf(float); float tanf(float); int isalnum(int); int isalpha(int); int iscntrl(int); " +
        "int isdigit(int); int isgraph(int); int islower(int); int isprint(int); int ispunct(int); int isspace(int); int isupper(int); int isxdigit(int); int tolower(int); int toupper(int); void * fopen(char *,char *); " +
        "void * _wfopen(wchar_t *,wchar_t *); void * _fdopen(int,char *); int fclose(void *); int feof(void *); int ferror(void *); int fflush(void *); int fgetc(void *); int fputc(int,void *); int getc(void *); " +
        "int putc(int,void *); int putchar(int); int fputs(char *,void *); char * fgets(char *,int,void *); size_t fread(void *,size_t,size_t,void *); size_t fwrite(void *,size_t,size_t,void *); " +
        "int fseek(void *,long,int); long ftell(void *); void rewind(void *); void clearerr(void *); int setvbuf(void *,char *,int,size_t); int _fileno(void *); int _isatty(int); int _setmode(int,int); " +
        "int printf(char *,...); int fprintf(void *,char *,...); int sprintf(char *,char *,...); int sprintf_s(char *,size_t,char *,...); int _snprintf(char *,size_t,char *,...); int sscanf(char *,char *,...); " +
        "int vfprintf(void *,char *,char *); int vsprintf(char *,char *,char *); int _vsnprintf(char *,size_t,char *,char *); int _access(char *,int); int _chmod(char *,int); int _close(int); int _open(char *,int,...); " +
        "int _wopen(wchar_t *,int,...); int _read(int,void *,unsigned int); int _write(int,void *,unsigned int); long _lseek(int,long,int); __int64 _lseeki64(int,__int64,int); int _mkdir(char *); int _rmdir(char *); " +
        "int _unlink(char *); int remove(char *); int rename(char *,char *); int _dup(int); int _putenv(char *); char * getenv(char *); int _getpid(void); int * _errno(void); int _umask(int); __int64 _time64(__int64 *); " +
        "void * _localtime64(__int64 *); void * _gmtime64(__int64 *); __int64 _mktime64(void *); size_t strftime(char *,size_t,char *,void *); char * setlocale(int,char *); size_t wcstombs(char *,wchar_t *,size_t); " +
        "size_t mbstowcs(wchar_t *,char *,size_t); size_t wcslen(wchar_t *); ";
    static readonly Dictionary<string, (string ret, string[] pars)> D = DECLS.Split("; ", StringSplitOptions.RemoveEmptyEntries).Select(x => Regex.Match(x, @"^(.*?)\s*(\w+)\((.*)\)$")).ToDictionary(m => m.Groups[2].Value,
        m => (type(m.Groups[1].Value), m.Groups[3].Value is "void" ? [] : m.Groups[3].Value.Split(',').Select(type).ToArray()));
    static string type(string t) => t.Trim() == "size_t" ? "unsigned __int64" : t.Trim();
    /// <summary>the declaration in the form of rcext.prototype, null = a name that is not in the list</summary>
    public static Obj? of(string n) {
        if (!D.TryGetValue(n, out var d)) return null;
        Lst<Val> P = new(d.pars.Select(p => (Val)p)); if (P.Count > 0 && P[-1L] == "...") P[-1L] = "void";
        return new([("name", n), ("params", Val.Of(P)), ("static", false), ("cls", default(Val)), ("ret", d.ret)]);
    }
}
