// Client-side half of the custom [BookableDate] attribute (server half: Validation/Attributes.cs).
(function ($) {
  if (!$ || !$.validator) return;

  $.validator.addMethod('bookabledate', function (value, element, max) {
    if (!value) return true;
    const picked = new Date(value + 'T00:00:00');
    const today = new Date(); today.setHours(0, 0, 0, 0);
    const limit = new Date(today); limit.setDate(limit.getDate() + parseInt(max, 10));
    return picked >= today && picked <= limit;
  });

  $.validator.unobtrusive.adapters.add('bookabledate', ['max'], function (options) {
    options.rules.bookabledate = options.params.max;
    options.messages.bookabledate = options.message;
  });
})(window.jQuery);
