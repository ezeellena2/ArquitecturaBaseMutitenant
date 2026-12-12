using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Validation;

internal sealed class FormLibraryListRequestValidator() : PagedRequestValidator<FormLibraryListRequest>([]);

internal sealed class FormLibraryCategoryRequestValidator() : PagedRequestValidator<FormLibraryCategoryRequest>([]);
