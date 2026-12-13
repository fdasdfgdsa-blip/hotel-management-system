export function totals(booking) {
  const note = booking.status === 'Cancelled' ? ' · Бронь отменена, услуги сняты. Сумма справочная.' :
    booking.status === 'CheckedOut' ? ' · Учтены услуги до момента выезда включительно.' : '';
  return 'Проживание: ' + booking.totalPrice + ' ₽ · Услуги: ' + booking.servicesTotal +
    ' ₽ · Итого: ' + booking.grandTotal + ' ₽' + note;
}

export function serviceLine(service, booking, path, send, reload, report) {
  const line = document.createElement('li');
  line.textContent = service.name + ' × ' + service.quantity + ' · ' +
    new Date(service.serviceDate).toLocaleString('ru-RU') + ' · ' +
    (service.price * service.quantity).toFixed(2) + ' ₽ ';
  if (!['Created','CheckedIn'].includes(booking.status) || new Date(service.serviceDate) <= new Date()) return line;
  for (const method of ['PUT','DELETE']) {
    const button = document.createElement('button');
    button.type = 'button';
    button.className = 'secondary';
    button.textContent = method === 'PUT' ? 'Количество' : 'Отменить услугу';
    button.onclick = async () => {
      let body;
      if (method === 'PUT') {
        const quantity = prompt('Количество', service.quantity);
        if (quantity === null) return;
        if (!Number.isInteger(Number(quantity)) || Number(quantity) < 1 || Number(quantity) > 100)
          return report('Введите целое количество от 1 до 100.');
        body = { quantity: Number(quantity) };
      } else if (!confirm('Отменить услугу?')) return;
      button.disabled = true;
      try {
        await send(path + '/' + service.id, method, body);
        await reload();
      } catch (error) { report(error.message); }
      finally { button.disabled = false; }
    };
    line.append(button);
  }
  return line;
}
